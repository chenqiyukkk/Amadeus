"""Current-user DPAPI storage for one bounded, printable ASCII record."""

import ctypes as c
from contextlib import ExitStack, contextmanager
from functools import wraps
import os
from pathlib import Path
import re
import stat
import tempfile


class CredentialError(Exception):
    def __init__(self):
        super().__init__("Private credential unavailable.")


_LIMIT = 4096
_MAX_BLOB = 65536
_UI_FORBIDDEN = 1  # No CRYPTPROTECT_LOCAL_MACHINE. Always use the calling user.
_OPEN_REPARSE_POINT = 0x00200000
_BACKUP_SEMANTICS = 0x02000000
_READ_ATTRIBUTES = 0x80
_GENERIC_READ = 0x80000000


class _Blob(c.Structure):
    _fields_ = [("size", c.c_uint32), ("data", c.c_void_p)]


if os.name == "nt":
    import msvcrt

    _crypt = c.WinDLL("crypt32.dll", winmode=0x800)
    _kernel = c.WinDLL("kernel32.dll", winmode=0x800, use_last_error=True)
    _blob = c.POINTER(_Blob)
    for _function in (_crypt.CryptProtectData, _crypt.CryptUnprotectData):
        _function.argtypes = (_blob, c.c_void_p, _blob, c.c_void_p, c.c_void_p, c.c_uint32, _blob)
        _function.restype = c.c_int
    _kernel.LocalFree.argtypes = (c.c_void_p,)
    _kernel.LocalFree.restype = c.c_void_p
    _kernel.GetDriveTypeW.argtypes = (c.c_wchar_p,)
    _kernel.GetDriveTypeW.restype = c.c_uint32
    _kernel.GetFileAttributesW.argtypes = (c.c_wchar_p,)
    _kernel.GetFileAttributesW.restype = c.c_uint32
    _kernel.CreateFileW.argtypes = (c.c_wchar_p, c.c_uint32, c.c_uint32, c.c_void_p,
                                    c.c_uint32, c.c_uint32, c.c_void_p)
    _kernel.CreateFileW.restype = c.c_void_p
    _kernel.CloseHandle.argtypes = (c.c_void_p,)
    _kernel.CloseHandle.restype = c.c_int


def _guard(method):
    @wraps(method)
    def guarded(*args, **kwargs):
        try:
            return method(*args, **kwargs)
        except Exception:
            pass
        # Neither native error details, filenames nor decode errors escape.
        raise CredentialError() from None
    return guarded


def _validate(value, limit):
    if (type(value) is not str or not 1 <= len(value) <= limit
            or not value.isascii() or not value.isprintable()):
        raise CredentialError()
    return value


def _dpapi(data, *, protect, limit, purpose, max_blob):
    """Bind the record to this application purpose as well as the Windows user."""
    buf = (c.c_ubyte * len(data)).from_buffer(data)
    scope = c.create_string_buffer(purpose)
    source = _Blob(len(data), c.addressof(buf))
    entropy = _Blob(len(scope) - 1, c.addressof(scope))
    result = _Blob()
    function = _crypt.CryptProtectData if protect else _crypt.CryptUnprotectData
    try:
        if not function(c.byref(source), None, c.byref(entropy), None, None,
                        _UI_FORBIDDEN, c.byref(result)):
            raise CredentialError()
        if not result.data or not 1 <= result.size <= (max_blob if protect else limit):
            raise CredentialError()
        if protect:
            return c.string_at(result.data, result.size)
        raw = (c.c_ubyte * result.size).from_address(result.data)
        return _validate(str(raw, "ascii"), limit)
    finally:
        c.memset(source.data, 0, source.size)
        if result.data:
            c.memset(result.data, 0, result.size)
            _kernel.LocalFree(result.data)


def _open(path, *, directory):
    # OPEN_EXISTING, no delete sharing. Pin each ancestor while using its child.
    handle = _kernel.CreateFileW(str(path), _READ_ATTRIBUTES if directory else _GENERIC_READ,
                                 3 if directory else 1, None, 3,
                                 _OPEN_REPARSE_POINT | _BACKUP_SEMANTICS, None)
    if handle == c.c_void_p(-1).value:
        if c.get_last_error() in (2, 3):
            raise FileNotFoundError()
        raise CredentialError()
    return handle


def _check(info, *, directory):
    if info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise CredentialError()
    if directory:
        if not stat.S_ISDIR(info.st_mode):
            raise CredentialError()
    elif not stat.S_ISREG(info.st_mode) or info.st_nlink != 1:
        raise CredentialError()


def _inspect(path, *, directory):
    # lstat can resolve reparse tags other than name surrogates on Windows.
    attributes = _kernel.GetFileAttributesW(str(path))
    if attributes == 0xFFFFFFFF:
        if c.get_last_error() in (2, 3):
            raise FileNotFoundError()
        raise CredentialError()
    if attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise CredentialError()
    _check(path.lstat(), directory=directory)


@contextmanager
def _target(path, *, create=False):
    if (os.name != "nt" or not path.is_absolute() or len(path.drive) != 2
            or not path.name or _kernel.GetDriveTypeW(path.anchor) != 3):
        raise CredentialError()
    for part in path.parts[1:]:
        if (part.endswith((" ", ".")) or any(ch in '<>:"|?*' or ord(ch) < 32 for ch in part)
                or (os.path.isreserved(part) if hasattr(os.path, "isreserved") else Path(part).is_reserved())):
            raise CredentialError()
    with ExitStack() as stack:
        for parent in reversed(path.parents):
            if parent == Path(path.anchor):
                continue
            try:
                handle = _open(parent, directory=True)
            except FileNotFoundError:
                if not create:
                    yield False
                    return
                parent.mkdir(mode=0o700, exist_ok=True)
                handle = _open(parent, directory=True)
            stack.callback(_kernel.CloseHandle, handle)
            _inspect(parent, directory=True)
        try:
            _inspect(path, directory=False)
        except FileNotFoundError:
            yield False
        else:
            yield True


class PrivateCredential:
    limit = _LIMIT
    max_blob = _MAX_BLOB
    purpose = b"Amadeus:private-settings:v1"

    @_guard
    def __init__(self, path: Path):
        self._path = Path(path)

    def open_budget(self):
        # Independent records. Credential rotation and history deletion never
        # own this directory's spending summary or its lifetime writer lock.
        return BudgetFile(self._path.parent)

    @_guard
    def save(self, key: str) -> None:
        value = _validate(key, self.limit)
        with _target(self._path, create=True):
            ciphertext = _dpapi(bytearray(value, "ascii"), protect=True, limit=self.limit,
                                purpose=self.purpose, max_blob=self.max_blob)
            fd, name = tempfile.mkstemp(dir=self._path.parent, prefix=".amadeus-", suffix=".tmp")
            try:
                with os.fdopen(fd, "wb") as stream:
                    # DPAPI can ignore trailing bytes. Require exactly one framed record.
                    stream.write(len(ciphertext).to_bytes(4, "little"))
                    stream.write(ciphertext)
                    stream.flush()
                    os.fsync(stream.fileno())
                os.replace(name, self._path)
            except BaseException:
                Path(name).unlink(missing_ok=True)
                raise

    @_guard
    def read(self) -> str | None:
        with _target(self._path) as exists:
            if not exists:
                return None
            handle = _open(self._path, directory=False)
            try:
                fd = msvcrt.open_osfhandle(handle, os.O_RDONLY | os.O_BINARY)
            except BaseException:
                _kernel.CloseHandle(handle)
                raise
            with os.fdopen(fd, "rb") as stream:
                _check(os.fstat(fd), directory=False)
                expected = int.from_bytes(stream.read(4), "little")
                if not 1 <= expected <= self.max_blob:
                    raise CredentialError()
                ciphertext = bytearray(stream.read(expected + 1))
            if len(ciphertext) != expected:
                raise CredentialError()
            return _dpapi(ciphertext, protect=False, limit=self.limit, purpose=self.purpose,
                          max_blob=self.max_blob)

    @_guard
    def delete(self) -> None:
        with _target(self._path) as exists:
            if exists:
                self._path.unlink(missing_ok=True)


class ProfileCredential(PrivateCredential):
    # Allow 16 profiles including worst-case JSON escaping of full-length
    # credentials. The outer DPAPI frame and the separate ledger stay bounded.
    limit = 56 * 1024

    def open_history(self):
        return HistoryFiles(self._path.parent / "chat")


class BudgetBusy(Exception):
    pass


def _writer(path):
    # OPEN_ALWAYS, no sharing. Keep the handle for the lifetime of the owner.
    with _target(path, create=True):
        handle = _kernel.CreateFileW(str(path), _GENERIC_READ | 0x40000000,
                                     0, None, 4, _OPEN_REPARSE_POINT, None)
        if handle == c.c_void_p(-1).value:
            if c.get_last_error() == 32:
                raise BudgetBusy()
            raise CredentialError()
        try:
            fd = msvcrt.open_osfhandle(handle, os.O_RDWR | os.O_BINARY)
        except BaseException:
            _kernel.CloseHandle(handle)
            raise
        guard = os.fdopen(fd, "r+b", buffering=0)
        try:
            _check(os.fstat(fd), directory=False)
            return guard
        except BaseException:
            guard.close()
            raise


class HistoryFile(PrivateCredential):
    # At most 200 pairs, including escaped non-BMP code points. Separate
    # purposes prevent swapping a credential, a selector and a transcript.
    limit = 6 * 1024 * 1024
    max_blob = limit + 8192

    def __init__(self, path):
        super().__init__(path)
        self.purpose = b"Amadeus:chat:v1:" + path.name.encode("ascii")

    def revision(self):
        # Used only to skip decrypting inactive, unchanged records on launch.
        # Selection always reads and authenticates the complete transcript.
        try:
            with _target(self._path) as exists:
                if exists:
                    info = self._path.lstat()
                    return [info.st_mtime_ns, info.st_size, info.st_ino]
        except (OSError, CredentialError):
            pass
        return None


class HistoryFiles:
    """No caller-supplied filenames. Only non-empty threads have a file."""

    @_guard
    def __init__(self, folder):
        self.folder = folder
        self.selection = HistoryFile(folder / "selected.dpapi")
        self.catalog = HistoryFile(folder / "catalog.dpapi")
        self.guard = _writer(folder / "history.lock")

    @_guard
    def ids(self):
        with _target(self.selection._path):
            return [p.stem for p in self.folder.iterdir() if re.fullmatch(r"[0-9a-f]{32}\.dpapi", p.name)]

    def thread(self, ident):
        if self.guard.closed or not re.fullmatch("[0-9a-f]{32}", ident):
            raise CredentialError()
        return HistoryFile(self.folder / (ident + ".dpapi"))

    def close(self):
        self.guard.close()


class BudgetFile:
    """Single writer across service processes. Windows releases it after a crash."""

    def __init__(self, folder):
        self.record = PrivateCredential(folder / "budget.v1.dpapi")
        path = folder / "budget.v1.lock"
        # Never lock the record itself: save() atomically replaces that file.
        self.guard = _writer(path)
        try:
            # This marker survives credential deletion. Never treat a
            # missing or damaged previously initialised record as new.
            marker = self.guard.read(2)
            if marker not in (b"", b"1"):
                raise CredentialError()
            self.current = self.record.read()
            if marker and self.current is None:
                raise CredentialError()
            self.initialized = bool(marker)
        except BaseException:
            self.guard.close()
            raise

    def _mark(self, marker):
        self.guard.seek(0)
        if self.guard.write(marker) != 1:
            raise CredentialError()
        os.fsync(self.guard.fileno())

    def check(self):
        if self.guard.closed or self.record.read() != self.current:
            raise CredentialError()

    def save(self, raw, *, overrun=False):
        self.check()
        # A failed settlement normally leaves the full reservation in place.
        # If actual usage exceeded the hold, forbid restart on an old summary.
        if overrun:
            self._mark(b"!")
        self.record.save(raw)
        self.current = raw
        if overrun or not self.initialized:
            self._mark(b"1")
            self.initialized = True

    def close(self):
        self.guard.close()
