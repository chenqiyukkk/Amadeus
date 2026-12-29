# 交给 01 的冷更新与揭层确认约定

本轮只改 `launcher-v1`。项目根入口仍由 01 集成。不要把这里的开发 EXE 复制成根入口，避免丢失 01 的隔离验收入口。

## 合并顺序

1. 保留 [Launcher.cs](src/Launcher.cs)、[Checks.cs](src/Checks.cs)、[Update.cs](src/Update.cs)、[Dialogs.cs](src/Dialogs.cs) 的现有编译顺序，沿用 `integration/ProductEntry.cs` 转交日常启动。新代码仍只用这四份启动器源码和原有编译引用。图标、清单和主程序参数没有变化。
2. 由 01 在适当的集成窗口使用现有 `integration/build-product.ps1` 重新构建根入口，确认两项内嵌摘要和当前桌面源码清单。已装二进制如果已经更新，先核对当前文件，避免为更换入口重复触发升级。请勿用历史 ZIP、旧版根入口或其他脚本覆盖未完成事务。已有托盘实例保持原状。
3. 在根目录用 `& .\launcher-v1\Pack-Portable.ps1 -CheckOnly` 复核。检查遇到未提交事务、孤立备份或未同步的根入口都会阻断。即使全部通过也要等 01 明确确认当前版本戳。详见[发布条件](RELEASE.md)。
4. 本次未在真实桌面执行更新。下一次用户正常打开时，再由 01 对照新日常 PID 的启动报告、两项磁盘摘要和真实窗口层级，按 [QA 验收单](../quality-v1/ACCEPTANCE.md) 检查控件、前台往返与可见首帧。这里的模拟测试不替代桌面验收。

## 宿主需要保持的日志字段

本实现使用 01 现有 [NativeDesktop.cs](../desktop/NativeDesktop.cs) 与 [Stage.cs](../desktop/Stage.cs) 输出，无需额外参数或新的后台服务。请 01 合并时确认以下约定，字段格式或顺序变化需要同步更新解析器和模拟宿主。

启动器以应用根为工作目录，直接启动 `desktop/bin/Amadeus.Desktop.exe --local --desktop`。核对自己创建的子进程句柄、PID 和 Preview 锁，读取 `desktop/.cache/native-desktop.txt` 的完整记录。一个报告只接受一个新会话。时间戳须为宿主现用的往返格式，按时间排列，不早于启动。超过 64 KiB、末尾未写完整、读写冲突和缺少证据都不能提交。其他普通诊断行允许穿插。

| 顺序 | 必须出现的证据 |
| --- | --- |
| 1 | 以截断模式写入的 `mode=native verify=False displays=… process=… manager=…`，PID 精确匹配，排除验证进程 |
| 2 | `host=desktop-local build=… sha256=… chat=NativeChat voice=muted` 和 `actions-file sha256=… ui=desktop-glass orbit=v2`，两个完整 SHA-256 分别与保持只读句柄的程序文件匹配 |
| 3 | `tray=created`，随后出现 `attached … alpha=0` |
| 4 | `injected bridge=… layout=…`，摘要按宿主方式对解码后的 UTF-8 脚本计算。接着 `served avatar/kurisu2d/bundle.js bytes=… sha256=…` 与本地素材字节长度和摘要一致 |
| 5 | `revealed alpha=255 covered=… service=… animated2D=True preview=False layer=… servicePid=… foregroundUnchanged=…`，层句柄非零。此记录须继续放在 Player.Ready、Shell.Reveal 和交互初始化成功之后 |
| 6 | 同一揭层记录连续稳定至少 550 毫秒，再复核子进程、锁、日志、目录身份与更新请求，才允许提交。整次交接最多等待约 45 秒 |

`detached`、`FAIL`、`recover`、`shutdown`、`SKIP` 或新的附着使先前揭层失效，重新附着时需要重新核对脚本、素材和揭层。允许应用被其他窗口遮挡、本机对话降级或热键注册失败。这个确认说明宿主报告了真实挂载路径成功，无法证明显示器上已有用户能看到的像素。它依赖受信任的本地程序与报告目录，不能抵御本机恶意伪造，也不代表后续永不退出。

## 处理升级中断

- 交换前持有启动锁及宿主的 Preview、Check 两把锁，再查旧进程和文件共享占用。核对本次构建输出与更新请求，创建 `desktop/.amadeus-<32位GUID>/upgrade.pending`，先写临时文件并刷盘，再在同一目录改名。记录绑定该目录名、新旧整组文件摘要、原更新标记摘要和自身校验。恢复路径只由固定名称生成。
- 旧目录移至 `previous`，新目录从 `new` 进入 `desktop/bin`。原请求暂存为 `marker`。只有确认揭层后才能将事务记录改名为 `upgrade.committed`，且清理之前再次核对备份和当前版本。若提交后清理中断，遗留已提交目录不会触发回滚或被其他事务擅自删除。
- 提前退出会尝试整组恢复。进程仍在、锁忙、文件被占用时保留未完成记录及旧组合，尽量恢复原请求，已有新请求优先。不会强退进程，也不会覆盖正在使用的文件。两个版本分别以宿主、Actions、SDK、许可及收据共 8 个固定位置的摘要和缺失状态识别。
- `--check` 等只读入口遇未完成事务返回 6。下一次无参数正常双击先恢复，只有交换前、旧目录刚移走、已安装新目录这三种可验证状态能够自动处理。成功后提示再次双击重试并返回 6，不在同一次点击重新安装。发现同时存在多个未决事务、损坏记录、混用版本、备份替换或无法安全移动时，保留现场并提示。不要手工伪造收据、移除标记或拼接版本。
- 还原范围是桌面二进制目录及更新请求。外部脚本、人物素材、用户设置与数据均不随事务回退。中断测试通过独立进程退出和复原中间时序完成，未实测断电、存储硬件损坏或系统级故障。

## 可复跑验证

在项目根执行以下隔离测试。全部模拟项目锁均有独立名称。GUI 测试用开发 EXE 检查既有实例时，隔离目录内已移除真实宿主并禁用重建。

```powershell
& .\launcher-v1\Build.ps1
& .\launcher-v1\tests\Verify.ps1
python.exe -I -B -X utf8 .\launcher-v1\tests\Test-Recovery.py
python.exe -I -B -X utf8 -m unittest discover -s .\launcher-v1\tests -p "test_*.py" -v
```

- [GUI 和双击等价记录](tests/verified.txt)覆盖延迟揭层、揭层后 200 毫秒退出或撤层、只有托盘、错误 PID、错误组件和素材摘要、旧会话、真实 Windows 文件锁、恢复和再次重试。测试副本将超时缩短为 2.2 秒，稳定窗口仍为 550 毫秒。真实宿主源码仅在临时目录编译。
- [22 项恢复测试](reports/recovery-tests.txt)使用两版独立的模拟 EXE 和 DLL、真实 Windows 目录移动、共享锁及跨进程重启。未运行真实宿主。
- [发布检查测试](reports/gate-tests.txt)另含无 `native-rebuild` 却存在 `upgrade.pending` 的拒绝场景，以及 Orbit 安全修补前后文件的一致性检查。
- [旧版 QA 复现](../quality-v1/entry/README.md)绑定的是此前源码摘要。请 QA 复审新源码及故障测试后再调整其独立探针，本轮未改动 QA 目录。
