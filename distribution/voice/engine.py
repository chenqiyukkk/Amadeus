"""Offline GPT-SoVITS V5 Turbo for the Windows CPU voice component.

One instance per child process. Direct callers can diagnose failures by
constructing GsvEngine in a disposable child. The pipe never transmits logs.
"""
from __future__ import annotations

import gc
import hashlib
import importlib.machinery
import logging
import os
from pathlib import Path
import sys
import tempfile
import threading
import types
import zipfile
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager, redirect_stderr, redirect_stdout

_HERE = Path(__file__).resolve().parent
_CODE = _HERE / "gsv"
_GSV = _CODE / "GPT_SoVITS"
_WEIGHTS = _GSV / "pretrained_models"
_SITE = _HERE / "python/Lib/site-packages"
_RUNTIME = _HERE.parent / ".voice-runtime"
# The same released synthetic line used by the desktop. No source recordings,
# personal data, private installation or precomputed speaker tokens are used.
_CLIP = _HERE.parent / "conversation/.voice_cache/gsv-v5turbo-v1/companion.lines.18.ja-JP.wav"
_CLIP_SHA256 = "0eafc6a675d052543772b3bef9b1690160822e6631cb7dc2e5f6403276ae8bbe"
_PROMPT = "うん、何が問題かはっきりすれば、半分は解けたも同然よ。"
_LANGUAGES = {"ja-JP": "all_ja", "zh-CN": "all_zh"}
_SEED = 2026
_THREADS = max(1, min(4, (os.cpu_count() or 2) // 2))
_LOCK = threading.Lock()


def _spoken_text(line: str, locale: str) -> str:
    # The installed Japanese dictionary splits the given name into the
    # readings for 紅, 莉 and 栖. Supply its pronunciation only to the frontend.
    # Cache IDs, subtitle strings, validation and the reference stay unchanged.
    return line.replace("紅莉栖", "クリス") if locale == "ja-JP" else line


# lj1995/GPT-SoVITS (MIT), revision 8f8857563c040d542de108a2c18b0425abd6c9c5.
# Upstream deserializes pickle-based weights. Pin actual bytes before importing it.
_SHA256 = {
    "s1v3.ckpt": "87133414860ea14ff6620c483a3db5ed07b44be42e2c3fcdad65523a729a745a",
    "gsv-v5-pretrained/s2Gv5turbo.pth": "287b32a06b7d486f5303ec520468b0728fb01aac8b0f5d86fd5455c9a1d3e022",
    "gsv-v5-pretrained/vocoder.pth": "b7543c83222aa2105bb4efb56845086bc5f2eeba61243d723ffa062052b3221f",
    "chinese-hubert-base/pytorch_model.bin": "24164f129c66499d1346e2aa55f183250c223161ec2770c0da3d3b08cf432d3c",
    "chinese-hubert-base/config.json": "c3e5060a1277e0f078cc6be9da4528a605dba6ece93018981fe2c820e5c7b103",
    "chinese-hubert-base/preprocessor_config.json": "dcd684124d06722947939d41ea6ae58dbf10968c60a11a29f23ddc602c64a29b",
    "chinese-roberta-wwm-ext-large/pytorch_model.bin": "e53a693acc59ace251d143d068096ae0d7b79e4b1b503fa84c9dcf576448c1d8",
    "chinese-roberta-wwm-ext-large/config.json": "3d57de2fd7e80d0e5c8ff194f0bbb6baa10df7e43fc262a0cc71298a78b0a3e5",
    "chinese-roberta-wwm-ext-large/tokenizer.json": "173796956820ea27bd14f76bf28162607ff4254807e2948253eb5b46f5bb643b",
}


def _checked(path: Path) -> Path:
    if path.resolve(strict=True) != path:
        raise ValueError("unexpected component path")
    return path


def _verify(path: Path, expected: str) -> None:
    digest = hashlib.sha256()
    with _checked(path).open("rb") as source:
        for block in iter(lambda: source.read(2**20), b""):
            digest.update(block)
    if digest.hexdigest() != expected:
        raise ValueError("asset verification failed")


def _verify_installation() -> None:
    # Keep the offline pypinyin path, inference interface and prepared
    # Open JTalk dictionary. Missing dictionaries cause upstream to write to source.
    _checked(_GSV / "configs")
    _verify(_CLIP, _CLIP_SHA256)
    _verify(_GSV / "TTS_infer_pack/TTS.py", "1357148744371720a35619efd2a9303baed42901ec141dcaf04242632fe5c526")
    _verify(_GSV / "text/chinese2.py", "ce3cfbb104cbe147f3c9a0b633775208247e6b86d1336ab5c80fbb4bf745777b")
    dictionary = _GSV / "text/ja_userdic"
    _verify(dictionary / "user.dict", "b44817ce96e24be7bcfdd009d834b5237fe044dc9ed5f2f9709f71da9d506fed")
    _verify(dictionary / "userdict.csv", "d857e443ee48d9641096816a98996669602895411e4330d7d91d1dbe1103389f")
    _verify(dictionary / "userdict.md5", "77540a0350d4201a7e0d9359a5c30b667434dae9bc9e610bb9d9dd61ea4748a5")


def _verify_models():
    for name, digest in _SHA256.items():
        _verify(_WEIGHTS / name, digest)
    # Prevent Transformers from preferring an unverified alternate file.
    for folder in ("chinese-hubert-base", "chinese-roberta-wwm-ext-large"):
        if any(f"{folder}/{p.name}" not in _SHA256 for p in (_WEIGHTS / folder).iterdir()):
            raise ValueError("unexpected model assets")


def _offline(event, args):
    if event in {"socket.connect", "socket.bind", "socket.getaddrinfo",
                 "socket.sendto", "socket.sendmsg", "urllib.Request"}:
        raise PermissionError("offline speech worker")


def _configure_worker():
    # Called once, in the isolated worker, before importing Torch/Transformers.
    sys.addaudithook(_offline)
    sys.dont_write_bytecode = True
    _RUNTIME.mkdir(exist_ok=True)
    temp = _checked(_RUNTIME) / "tmp"
    temp.mkdir(exist_ok=True)
    tempfile.tempdir = str(_checked(temp))
    for key in list(os.environ):
        if key.upper().startswith(("HF_", "HUGGINGFACE_", "TRANSFORMERS_", "TORCH_")):
            del os.environ[key]
    if os.name == "nt":
        system = Path(os.environ["SystemRoot"])
        os.environ["PATH"] = os.pathsep.join(map(str, (
            system / "System32", system, _HERE / "python", _SITE / "torch/lib")))
    # Keep paths passed through the native Open JTalk API in ASCII even
    # when the parent folder contains spaces or non-Latin characters.
    dictionary = _checked(_SITE / "pyopenjtalk/dictionary")
    os.environ.update(
        OPEN_JTALK_DICT_DIR=os.path.relpath(dictionary, _CODE),
        AMADEUS_INFERENCE_ONLY="1", G2PW="0", language="en_US",
        TORCH_FORCE_WEIGHTS_ONLY_LOAD="1", CUDA_VISIBLE_DEVICES="",
        USE_TF="0", USE_FLAX="0", HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
        HF_HUB_DISABLE_TELEMETRY="1", HF_HUB_DISABLE_IMPLICIT_TOKEN="1",
        TOKENIZERS_PARALLELISM="false", DO_NOT_TRACK="1",
        HOME=str(_RUNTIME), USERPROFILE=str(_RUNTIME),
        APPDATA=str(_RUNTIME), LOCALAPPDATA=str(_RUNTIME),
        HF_HOME=str(_RUNTIME / "hf"), TORCH_HOME=str(_RUNTIME / "torch"),
        NUMBA_CACHE_DIR=str(_RUNTIME / "numba"), MPLCONFIGDIR=str(_RUNTIME / "mpl"),
        XDG_CACHE_HOME=str(_RUNTIME), XDG_CONFIG_HOME=str(_RUNTIME),
        TMP=str(temp), TEMP=str(temp), TMPDIR=str(temp), PYTHONDONTWRITEBYTECODE="1",
        OMP_NUM_THREADS=str(_THREADS), MKL_NUM_THREADS=str(_THREADS),
        OPENBLAS_NUM_THREADS="1", OMP_WAIT_POLICY="PASSIVE",
    )
    sys.path[:0] = [str(_checked(p)) for p in (_CODE, _GSV, _SITE)]
    sys.modules.setdefault("sklearn", None)


@contextmanager
def _v5_imports():
    """Defer the optional training and Chinese encoder stack in the pinned adapter."""
    import importlib
    import transformers
    def bind(module, name):
        def call(*args, **kwargs):
            return getattr(importlib.import_module(module), name)(*args, **kwargs)
        return call
    class LazyBert:
        @staticmethod
        def from_pretrained(*args, **kwargs):
            return transformers.AutoModelForMaskedLM.from_pretrained(*args, **kwargs)
    class LazyTokenizer:
        @staticmethod
        def from_pretrained(*args, **kwargs):
            return transformers.AutoTokenizer.from_pretrained(*args, **kwargs)
    def cached_mel(*args, **kwargs):
        if not args and kwargs == dict(sr=32000,n_fft=1280,n_mels=100,fmin=0,fmax=None):
            # Slaney filterbank for v5. Keep float32 rounding at each stage.
            import numpy as np
            log_step = np.log(6.4)/27
            mels = np.linspace(0.,15+np.log(16.)/log_step,102)
            hz = (200./3.)*mels
            hz[mels>=15] = 1000*np.exp(log_step*(mels[mels>=15]-15))
            ramps = hz[:,None]-np.fft.rfftfreq(1280,1./32000)
            steps = np.diff(hz)[:,None]
            weights=np.maximum(0,np.minimum(-ramps[:-2]/steps[:-1],ramps[2:]/steps[1:])).astype('float32')
            weights *= (2/(hz[2:]-hz[:-2]))[:,None]
            if hashlib.sha256(weights.tobytes()).hexdigest() == "a78b336d450afdef2fd15193a8d03faebc11fced4c183cdc65c1abe9e3e11b30":
                return weights
        return bind("librosa.filters", "mel")(*args,**kwargs)
    # The pinned v5 adapter uses chinese2 only. Optional older-version
    # training and super-resolution dependencies are imported on demand.
    packages = {
        "text.chinese": [], "feature_extractor.cnhubert": ["CNHubert"],
        "peft": ["LoraConfig", "get_peft_model"], "librosa.filters": ["mel"],
        "tools.audio_sr": ["AP_BWE"], "sv": ["SV"],
    }
    injected = {}
    try:
        for module,names in packages.items():
            if module not in sys.modules:
                lazy = types.ModuleType(module)
                lazy.__spec__ = importlib.machinery.ModuleSpec(module, None)
                for name in names:
                    setattr(lazy, name, cached_mel if module=='librosa.filters' else bind(module, name))
                sys.modules[module] = injected[module] = lazy
        for name, member in (("AutoModelForMaskedLM", LazyBert), ("AutoTokenizer", LazyTokenizer)):
            if name not in vars(transformers):
                setattr(transformers, name, member)
        yield
    finally:
        for module,lazy in injected.items():
            if sys.modules.get(module) is lazy:
                del sys.modules[module]
        for name,member in (("AutoModelForMaskedLM", LazyBert), ("AutoTokenizer", LazyTokenizer)):
            if vars(transformers).get(name) is member:
                delattr(transformers,name)


def _frontend() -> None:
    # The host supplies a single language. No language-detection models are needed.
    class Monolingual:
        @staticmethod
        def getTexts(text, lang):
            if lang not in ("ja", "zh"):
                raise ValueError("unsupported language")
            return [{"text": text, "lang": lang}]

    segmenter = types.ModuleType("text.LangSegmenter")
    segmenter.LangSegmenter = Monolingual
    sys.modules[segmenter.__name__] = segmenter


def _jieba():
    if "jieba_fast.posseg" in sys.modules:
        return
    import jieba
    import jieba.posseg

    jieba.dt.tmp_dir = tempfile.tempdir
    sys.modules["jieba_fast"] = jieba
    sys.modules["jieba_fast.posseg"] = jieba.posseg


@contextmanager
def _quiet():
    # Upstream prints the target, prompt, phonemes and tracebacks on both streams.
    with _LOCK, open(os.devnull, "w", encoding="utf-8") as sink:
        previous, level = Path.cwd(), logging.root.manager.disable
        with redirect_stdout(sink), redirect_stderr(sink):
            try:
                logging.disable(logging.CRITICAL)
                os.chdir(_checked(_CODE))
                yield
            finally:
                os.chdir(previous)
                logging.disable(level)


@contextmanager
def _cpu_weights(torch):
    """Use mapped checkpoints only within this worker's pinned TTS module.

    Transformers already maps its zip checkpoints. For the remaining three
    loads preserve the usual FP16 -> FP32 copy into CPU parameters. Replacing
    parameters with assign=True would invalidate the S1 decoder's references.
    """
    import TTS_infer_pack.TTS as tts
    from GPT_SoVITS.f5_tts.model.backbones import dit

    s2 = _WEIGHTS / "gsv-v5-pretrained/s2Gv5turbo.pth"
    allowed = {s2, _WEIGHTS / "gsv-v5-pretrained/vocoder.pth", _WEIGHTS / "s1v3.ckpt"}

    def mapped(file, *, map_location="cpu", weights_only=True):
        path = _checked(Path(file))
        if path not in allowed or str(map_location) != "cpu":
            raise ValueError("unexpected checkpoint")
        # All three SHA-256 pins identify standard, uncompressed torch.save
        # ZIPs. Never reinterpret a stream, a custom header or a legacy pickle.
        with zipfile.ZipFile(path) as archive:
            if (not any(n.endswith("/data.pkl") for n in archive.namelist())
                    or any(i.compress_type != zipfile.ZIP_STORED for i in archive.infolist())):
                raise ValueError("unexpected checkpoint format")
        return torch.load(str(path), map_location="cpu", weights_only=True, mmap=True)

    class LocalTorch:
        load = staticmethod(mapped)

        def __getattr__(self, name):
            return getattr(torch, name)

    keys = set()

    def read_s2(file):
        if Path(file) != s2:
            raise ValueError("unexpected V5 model")
        checkpoint = mapped(file)
        keys.update(checkpoint["weight"])
        return checkpoint

    original_block = dit.DiTBlock
    count = 0

    def empty_block(*args, **kwargs):
        # Only these 22 blocks are fully checkpoint-backed. Leave positional
        # buffers, codebooks and all other modules to their normal constructors.
        nonlocal count
        with torch.device("meta"):
            block = original_block(*args, **kwargs)
        prefix = f"cfm.estimator.transformer_blocks.{count}."
        params = tuple(block.named_parameters())
        if (len(params) != 14 or next(block.buffers(), None) is not None
                or any(prefix + name not in keys for name, _ in params)):
            raise ValueError("incomplete V5 transformer block")
        count += 1
        return block.to_empty(device="cpu")

    previous = tts.torch, tts.load_sovits_new
    try:
        tts.torch, tts.load_sovits_new = LocalTorch(), read_s2
        dit.DiTBlock = empty_block
        yield
        if count != 22:
            raise ValueError("unexpected V5 transformer depth")
    finally:
        dit.DiTBlock = original_block
        tts.torch, tts.load_sovits_new = previous


class GsvEngine:
    """Serialize inference and keep only the approved reference in memory."""

    def __init__(self):
        with _quiet():
            _configure_worker()
            self._load()

    def _load(self):
        _verify_installation()
        with ThreadPoolExecutor(max_workers=1) as pool:
            checked = pool.submit(_verify_models)
            import torch
            checked.result()
        import numpy as np

        if not hasattr(self, "_torch"):
            torch.set_num_threads(_THREADS)
            torch.set_num_interop_threads(1)
        _frontend()
        with _v5_imports():
            from TTS_infer_pack.TTS import TTS, TTS_Config, set_seed, splits

        class ReadOnlyConfig(TTS_Config):
            def save_configs(self, configs_path=None):
                self.update_configs()

        cfg = ReadOnlyConfig({"custom": {
            "version": "v5turbo", "device": "cpu", "is_half": False,
            "t2s_weights_path": str(_WEIGHTS / "s1v3.ckpt"),
            "vits_weights_path": str(_WEIGHTS / "gsv-v5-pretrained/s2Gv5turbo.pth"),
            "bert_base_path": str(_WEIGHTS / "chinese-roberta-wwm-ext-large"),
            "cnhuhbert_base_path": str(_WEIGHTS / "chinese-hubert-base"),
        }})

        class SessionTTS(TTS):
            def _init_models(self):
                # Finish the largest checkpoint first. S1 and the vocoder are
                # not needed for reference extraction. Chinese BERT stays lazy.
                self.init_vits_weights(self.configs.vits_weights_path)

            def init_vocoder(self, version):
                # The upstream V5 constructor normally loads the vocoder
                # before copying S2. Delay it until the reference is ready.
                if self.vits_model is not None:
                    super().init_vocoder(version)

            def chinese(self):
                if self.bert_model is None:
                    with torch.inference_mode(False), torch.no_grad():
                        _jieba()
                        super().init_bert_weights(self.configs.bert_base_path)
                    self.text_preprocessor.bert_model = self.bert_model
                    self.text_preprocessor.tokenizer = self.bert_tokenizer

            def empty_cache(self):
                # Upstream traverses the entire Python heap after every chunk.
                # The host parks idle workers, which is a better time to collect.
                pass

        with _cpu_weights(torch):
            model = SessionTTS(cfg)
            if (model.configs.version != "v5turbo" or model.configs.is_half
                    or str(model.configs.device) != "cpu"):
                raise RuntimeError("unexpected CPU voice configuration")
            model.init_cnhuhbert_weights(cfg.cnhuhbert_base_path)
            with torch.inference_mode():
                set_seed(_SEED)
                model.set_ref_audio(str(_CLIP))
            model.cnhuhbert_model = None
            gc.collect()
            model.init_t2s_weights(cfg.t2s_weights_path)
            model.init_vocoder(cfg.version)
        with torch.inference_mode():
            set_seed(_SEED)
            prompt = _PROMPT if _PROMPT[-1] in splits else _PROMPT + "。"
            phones, bert, normalized = model.text_preprocessor.segment_and_extract_feature_for_text(
                prompt, "all_ja", model.configs.version
            )
            model.prompt_cache.update(
                prompt_text=prompt, prompt_lang="all_ja", phones=phones,
                bert_features=bert, norm_text=normalized,
            )
        gc.collect()
        self._model, self._torch, self._np = model, torch, np

    def prepare(self, locale):
        if locale == "zh-CN":
            with _quiet():
                self._model.chinese()

    def park(self, light=False):
        # No GPU state exists. A low-memory park unloads all weights.
        with _quiet():
            if light:
                self._model = None
            gc.collect()

    def resume(self):
        if self._model is None:
            with _quiet():
                self._load()

    def synthesize(self, line: str, locale: str) -> bytes:
        """Return mono 48 kHz signed PCM16LE. The host applies playback gain."""
        if locale not in _LANGUAGES:
            raise ValueError("unsupported locale")
        if (not isinstance(line, str) or not line.strip() or len(line) > 240
                or any(c in line for c in "\0\r\n")):
            raise ValueError("invalid line")
        params = dict(
            text=_spoken_text(line, locale), text_lang=_LANGUAGES[locale],
            prompt_text=_PROMPT, prompt_lang="all_ja", ref_audio_path=str(_CLIP),
            seed=_SEED, top_k=15, top_p=1.0, temperature=1.0, text_split_method="cut0",
            batch_size=1, speed_factor=1.0, split_bucket=False, fragment_interval=0.15,
            use_cuda_graph=False, use_flash_attention=False, parallel_infer=True,
            streaming_mode=False, return_fragment=False, sample_steps=4,
        )
        with _quiet(), self._torch.inference_mode():
            if locale == "zh-CN":
                self._model.chinese()
            result = self._model.run(params)
            try:
                rate, audio = next(result)
                # Upstream yields silence on failure, then reloads the model.
                # Close immediately on that sentinel. The host owns recovery.
                if (rate != 48000 or audio.ndim != 1 or audio.dtype != self._np.int16
                        or not 0 < audio.size <= rate * 15 or not audio.any()):
                    raise ValueError("invalid speech output")
                if next(result, None) is not None:
                    raise ValueError("unexpected streaming output")
                return audio.astype("<i2", copy=False).tobytes()
            finally:
                result.close()
