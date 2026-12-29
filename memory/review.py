"""Local memory inspector. Without --db, only an in-memory demo is opened."""

import argparse
from datetime import date, datetime, timedelta
import os
from pathlib import Path
import sqlite3
import stat
import sys
import tkinter as tk
from tkinter import messagebox, simpledialog, ttk

if __package__:
    from .amadeus_memory import MemoryStore
else:
    from amadeus_memory import MemoryStore


KINDS = {"fact": "事实", "preference": "偏好", "study": "学习", "rule": "规则",
         "exception": "例外", "task": "任务", "plan": "计划", "hypothesis": "推测"}
STATUS = {"active": "生效中", "scheduled": "待生效", "expired": "已到期", "overridden": "暂被覆盖",
          "superseded": "已更正", "withdrawn": "已撤回", "unverified": "待核实"}
ORIGIN = {"user": "用户陈述", "legacy": "旧版记录", "model": "模型推测"}
CONFIDENCE = {"declared": "未经确认", "confirmed": "用户已确认", "unverified": "未经核实"}
PAGE = 40
INK, MUTED, WINE, PAPER = "#2D2631", "#665E6D", "#87344F", "#F5F3F4"
FONT = "Microsoft YaHei UI" if os.name == "nt" else "TkDefaultFont"


def checked_path(value):
    """Reject missing, unrelated, remote or redirected paths before opening SQLite."""
    if not value.strip() or value.lower().startswith(("\\\\", "//", "file:", ":memory:")):
        raise ValueError
    path = Path(value).absolute()
    if os.name == "nt":
        import ctypes
        if len(path.drive) != 2 or ctypes.windll.kernel32.GetDriveTypeW(path.anchor) not in (2, 3, 6):
            raise ValueError
    for part in (*reversed(path.parents), path):
        info = part.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError
    if not stat.S_ISREG(info.st_mode):
        raise ValueError
    with path.open("rb") as stream:
        header = stream.read(72)
    if not header.startswith(b"SQLite format 3\0") or header[68:72] != b"AMEM":
        raise ValueError
    return path


def seed_demo(store):
    for line in ("偏好[饮品]：我喜欢桂花乌龙茶", "事实[专业]：计算机科学", "规则[早读]：每天读两页",
                 "例外[早读]：明天休息", "任务[图书馆]：今天还书", "计划[运动]：明天打乒乓球",
                 "昨天学习3h", "更正昨天学习3h为4h"):
        store.add_event("demo", "user", line)
    source = store.add_event("demo", "assistant", "也许你喜欢蓝色。")
    store.suggest(source, "颜色", "可能喜欢蓝色")


def timestamp(value):
    return datetime.fromisoformat(value).strftime("%Y-%m-%d %H:%M %z")


def validity(row):
    start, end = row["valid_from"], row["valid_until"]
    if not end:
        return start + " 起"
    final = (date.fromisoformat(end) - timedelta(days=1)).isoformat()
    return start if final == start else f"{start} 至 {final}"


class EditDialog(simpledialog.Dialog):
    def __init__(self, root, text):
        self.original = text
        super().__init__(root, "更正内容")

    def body(self, parent):
        tk.Label(parent, text="保留原有效期和历史版本。新版默认仅保存在本机。", font=(FONT, 10)).pack(pady=8)
        self.editor = tk.Text(parent, width=46, height=7, wrap="char", font=(FONT, 11), padx=8, pady=8)
        self.editor.insert("1.0", self.original)
        self.editor.pack()
        return self.editor

    def buttonbox(self):
        bar = ttk.Frame(self, padding=10)
        bar.pack()
        ttk.Button(bar, text="取消", command=self.cancel).pack(side="left", padx=4)
        ttk.Button(bar, text="保存更正", command=self.ok).pack(side="left", padx=4)
        self.bind("<Escape>", self.cancel)

    def validate(self):
        value = self.editor.get("1.0", "end-1c").strip()
        if not 1 <= len(value) <= 480:
            messagebox.showwarning("更正内容", "请输入 1 至 480 个字符。", parent=self)
            return False
        self.result = value
        return True


class Review:
    def __init__(self, root, store, *, demo=False):
        self.root, self.store = root, store
        self.selected, self.offset = None, 0
        self.query, self.history, self.notice = tk.StringVar(root), tk.BooleanVar(root), tk.StringVar(root)
        root.title("Amadeus · 记忆检查" + (" · 演示" if demo else ""))
        root.geometry(f"{min(960, root.winfo_screenwidth()-60)}x{min(620, root.winfo_screenheight()-95)}")
        root.minsize(720, 460)
        root.configure(bg=PAPER)
        root.columnconfigure(0, weight=1)
        root.rowconfigure(2, weight=1)
        style = ttk.Style(root)
        style.theme_use("clam")
        style.configure(".", background=PAPER, foreground=INK, font=(FONT, 10))
        style.configure("TButton", padding=(7, 5))
        style.configure("Accent.TButton", background=WINE, foreground="white", borderwidth=0)
        style.map("Accent.TButton", background=[("disabled", "#D2CBD0"), ("active", "#68233F")],
                  foreground=[("disabled", "#645963")])
        style.configure("Danger.TButton", foreground="#A12E3F")
        style.configure("Treeview", rowheight=32, borderwidth=0, background="white", fieldbackground="white")
        style.map("Treeview", background=[("selected", "#F0DEE4")], foreground=[("selected", WINE)])
        head = tk.Frame(root, bg=INK, padx=18, pady=10)
        head.grid(row=0, column=0, sticky="ew")
        tk.Label(head, text="记忆检查", font=(FONT, 15, "bold"), bg=INK, fg="white").pack(side="left")
        badge = "合成演示   /   关闭即清空" if demo else "本机资料   /   本窗口不联网"
        tk.Label(head, text=badge, bg=INK, fg="#EFDBE2", font=(FONT, 10)).pack(side="right")

        tools = ttk.Frame(root, padding=(16, 10))
        tools.grid(row=1, column=0, sticky="ew")
        ttk.Label(tools, text="查找").pack(side="left", padx=(0, 8))
        field = ttk.Entry(tools, textvariable=self.query, font=(FONT, 10))
        field.pack(side="left", fill="x", expand=True, ipady=3)
        field.bind("<Return>", lambda _: self.search())
        ttk.Button(tools, text="搜索", command=self.search, width=6).pack(side="left", padx=6)
        ttk.Button(tools, text="清除条件", command=self.reset).pack(side="left")
        ttk.Checkbutton(tools, text="含历史版本", variable=self.history, command=self.search).pack(side="left", padx=12)
        ttk.Button(tools, text="刷新", command=self.refresh, width=6).pack(side="left")

        body = ttk.Frame(root, padding=(16, 0))
        body.grid(row=2, column=0, sticky="nsew")
        body.rowconfigure(0, weight=1)
        body.columnconfigure(0, weight=5, uniform="pane")
        body.columnconfigure(1, weight=6, uniform="pane")
        left = ttk.Frame(body, padding=(0, 0, 10, 0))
        left.grid(row=0, column=0, sticky="nsew")
        left.columnconfigure(0, weight=1)
        left.rowconfigure(0, weight=1)
        self.tree = ttk.Treeview(left, columns=("kind", "text", "status"), show="headings", selectmode="browse")
        for name, title, width in (("kind", "类别", 54), ("text", "内容", 140), ("status", "状态", 78)):
            self.tree.heading(name, text=title)
            self.tree.column(name, width=width, minwidth=40, stretch=name == "text")
        self.tree.grid(row=0, column=0, sticky="nsew")
        self.scroll(left, self.tree)
        self.tree.bind("<<TreeviewSelect>>", lambda _: self.show_selection())
        pages = ttk.Frame(left, padding=(0, 8, 0, 0))
        pages.grid(row=1, column=0, columnspan=2, sticky="ew")
        self.prev = ttk.Button(pages, text="上一页", command=lambda: self.move(-1))
        self.prev.pack(side="left")
        self.next = ttk.Button(pages, text="下一页", command=lambda: self.move(1))
        self.next.pack(side="right")
        self.page = ttk.Label(pages, anchor="center")
        self.page.pack(fill="both", expand=True)

        right = ttk.Frame(body)
        right.grid(row=0, column=1, sticky="nsew")
        right.columnconfigure(0, weight=1)
        right.rowconfigure(0, weight=1)
        self.detail = tk.Text(right, wrap="char", width=1, height=1, relief="flat", padx=15, pady=10,
                              font=(FONT, 10), fg=INK, state="disabled", spacing3=4, exportselection=False)
        self.detail.grid(row=0, column=0, sticky="nsew")
        self.scroll(right, self.detail)
        self.detail.tag_configure("title", font=(FONT, 13, "bold"), spacing3=8)
        self.detail.tag_configure("meta", foreground=MUTED, font=(FONT, 9))
        self.detail.tag_configure("accent", foreground=WINE, font=(FONT, 10, "bold"), spacing1=6)
        self.buttons = {}
        actions = ttk.Frame(right)
        actions.grid(row=1, column=0, columnspan=2, sticky="ew")
        for i, (key, title) in enumerate((("confirm", "确认内容"), ("revise", "更正"), ("undo", "撤销更正"),
                                          ("share", "允许云端"), ("withdraw", "撤回条目"), ("delete", "永久删除"))):
            actions.columnconfigure(i % 3, weight=1, uniform="buttons")
            button = ttk.Button(actions, text=title, command=lambda k=key: self.act(k),
                                style={"share": "Accent.TButton", "delete": "Danger.TButton"}.get(key, "TButton"))
            button.grid(row=i // 3, column=i % 3, sticky="ew", padx=2, pady=(7, 0))
            self.buttons[key] = button
        ttk.Label(root, textvariable=self.notice, foreground=MUTED, padding=(16, 9)).grid(row=3, column=0, sticky="ew")
        self.refresh()

    @staticmethod
    def scroll(parent, widget):
        bar = ttk.Scrollbar(parent, command=widget.yview, orient="vertical")
        bar.grid(row=0, column=1, sticky="ns")
        widget.configure(yscrollcommand=bar.set)

    def reset(self):
        self.history.set(False)
        self.query.set("")
        self.search()

    def search(self):
        self.offset = 0
        self.refresh()

    def move(self, step):
        self.offset = max(0, self.offset + step * PAGE)
        self.refresh()

    def refresh(self, prefer=None):
        if prefer is None and self.selected:
            prefer = self.selected["id"]
        self.tree.delete(*self.tree.get_children())
        self.render(None)
        self.prev.configure(state="disabled")
        self.next.configure(state="disabled")
        try:
            rows = self.store.list_memories(self.query.get().strip(), include_history=self.history.get(),
                                            limit=PAGE + 1, offset=self.offset)
        except (ValueError, sqlite3.Error):
            self.notice.set("无法读取。请缩短搜索词或稍后刷新。")
            return
        if not rows and self.offset:
            self.offset = 0
            return self.refresh()
        for row in rows[:PAGE]:
            preview = " ".join(row["text"].split())[:90]
            self.tree.insert("", "end", iid=str(row["id"]), values=(
                KINDS.get(row["kind"], "记忆"), preview, STATUS.get(row["status"], "未知")))
        self.prev.configure(state="normal" if self.offset else "disabled")
        self.next.configure(state="normal" if len(rows) > PAGE else "disabled")
        self.page.configure(text=f"第 {self.offset // PAGE + 1} 页")
        self.notice.set("确认内容不会授权分享。仅生效、已确认且不超过 96 字的内容可申请授权。" if rows else "当前列表为空。")
        if rows:
            key = str(prefer) if self.tree.exists(str(prefer)) else str(rows[0]["id"])
            self.tree.selection_set(key)
            self.tree.see(key)
            self.show_selection()

    def show_selection(self):
        choice = self.tree.selection()
        try:
            self.render(self.store.inspect_memory(int(choice[0])) if choice else None)
        except (ValueError, sqlite3.Error):
            self.render(None)
            self.notice.set("这一条已变化或暂时不可用，请刷新。")

    def render(self, item):
        self.selected = item
        text = self.detail
        text.configure(state="normal")
        text.delete("1.0", "end")
        for button in self.buttons.values():
            button.configure(state="disabled")
        self.buttons["share"].configure(text="允许云端")
        if item:
            shared = item["scope"] == "cloud_eligible"
            label = f'{KINDS.get(item["kind"], "记忆")}  #{item["id"]}'
            if item["topic"]:
                label += "  ·  " + item["topic"]
            text.insert("end", label + "\n", "accent")
            text.insert("end", item["text"] + "\n", "title")
            text.insert("end", "  ·  ".join((STATUS[item["status"]], ORIGIN[item["origin"]],
                        CONFIDENCE[item["confidence"]], "已授权云端" if shared else "仅本机")) + "\n", "accent")
            text.insert("end", f'有效期    {validity(item)}\n记录于    {timestamp(item["recorded_at"])}\n', "meta")
            if item["supersedes_id"]:
                text.insert("end", f'此版本更正了 #{item["supersedes_id"]}\n', "meta")
            text.insert("end", f'原始来源  ·  {item["evidence_count"]} 条\n', "accent")
            for source in item["sources"]:
                author = "用户" if source["role"] == "user" else "助手"
                text.insert("end", f'{author}  #{source["id"]}    {timestamp(source["occurred_at"])}\n', "meta")
                text.insert("end", source["text"] + "\n")
            current = item["status"] not in ("superseded", "withdrawn") and item["origin"] != "model"
            confirmed = item["confidence"] == "confirmed"
            can_grant = current and confirmed and item["status"] == "active" and len(item["text"]) <= 96
            enabled = {"confirm": current and not confirmed, "revise": current, "withdraw": current,
                       "undo": current and item["supersedes_id"], "delete": True, "share": shared or can_grant}
            self.buttons["share"].configure(text="撤销授权" if shared else "允许云端")
            for action, active in enabled.items():
                if active:
                    self.buttons[action].configure(state="normal")
        else:
            text.insert("end", "选择一条记忆查看详情", "meta")
        text.configure(state="disabled")
        text.yview_moveto(0)

    def act(self, key):
        item = self.selected
        if not item or self.buttons[key].instate(["disabled"]):
            return
        ident = item["id"]
        grant = item["scope"] != "cloud_eligible"
        prompts = {
            "confirm": "已核对内容及原始来源，确认这条记忆准确？此操作不会授权分享。",
            "undo": "恢复更正之前的内容？恢复后的版本仅保存在本机。",
            "share": ("允许云端模型在相关对话中使用此版本的内容？开启云端记忆功能后，"
                      "相关问题可附带这条内容，不附来源原话。可随时撤销，已发送的内容无法收回。"
                      if grant else "停止今后分享此版本？已发送的内容无法收回。"),
            "withdraw": "停止使用此条目？可勾选“含历史版本”查看撤回的内容。",
            "delete": "永久删除这条记忆、同一生效日的所有修订和关联来源原话？此操作无法撤销。",
        }
        if key == "revise":
            value = EditDialog(self.root, item["text"]).result
            if not value or value == item["text"]:
                return
        elif not messagebox.askyesno(f'记忆 #{ident} · {self.buttons[key].cget("text")}', prompts[key],
                                     parent=self.root, default="no"):
            return
        try:
            if self.store.inspect_memory(ident) != item:
                self.refresh()
                self.notice.set("该条目已发生变化，请重新核对。")
                return
            if key == "revise":
                ident = self.store.revise(ident, value)
            elif key == "undo":
                ident = self.store.undo_correction(ident)
            elif key == "share":
                self.store.set_cloud_eligible(ident, grant)
            elif key == "confirm":
                self.store.confirm(ident)
            elif key == "withdraw":
                self.store.withdraw(ident)
            elif key == "delete":
                if not self.store.delete(ident):
                    self.refresh()
                    self.notice.set("此条目已被删除。")
                    return
        except (ValueError, sqlite3.Error):
            self.refresh()
            self.notice.set("操作未完成。请核对条目状态、隐私限制和内容长度。")
            return
        self.refresh(prefer=ident)
        self.notice.set("已更新本机记录。本窗口没有发送任何内容。")


def main():
    parser = argparse.ArgumentParser(description="本地记忆检查窗口。默认使用临时合成样本。")
    parser.add_argument("--db", metavar="PATH", help="显式打开已有的本地 Amadeus 记忆库")
    args = parser.parse_args()
    try:
        path = ":memory:" if args.db is None else checked_path(args.db)
        with MemoryStore(path) as store:
            if args.db is None:
                seed_demo(store)
            root = tk.Tk()
            root.withdraw()
            Review(root, store, demo=args.db is None)
            root.deiconify()
            root.mainloop()
    except (OSError, ValueError, sqlite3.Error, tk.TclError):
        print("未能打开检查窗口。请确认本机有 Tk 和可用的 Amadeus 记忆库。", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
