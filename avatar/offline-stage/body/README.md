# 全身离线动作

加载 manifest.js，按本目录解析 src。单帧 480 × 800，24 fps，帧号从 0 开始，按行优先。脚底锚点 (240,783) 位于最后一个有覆盖的像素行下沿。preview.jpg 从上至下按 manifest 顺序，每段抽取 8 帧。运行时只需 manifest.js 和七张 WebP，跟手可选 palm.json。

- 正面 idle 在第 0 帧接转身。转身 0–20 帧，20 与同方向走路 0 完全相同。倒放回正时等走路回到 0，拼接时共用重复帧。直接从任意步态切回会跳姿势。
- 行走一周期 24 帧，两步。原幅每秒 ±300.8 px，位移按显示高度 / 800 缩放。相位和位移使用同一时钟，转身原地完成。
- reach 第 15–24 帧右手挂点 (103.174,315.734)，推荐第 19 帧接取。palm.json 的 xy 是逐帧 Grip_R 投影，原点在单帧左上，向右和向下为正。它是物体吸附点，非手掌网格质心。
- wave 和 reach 首尾均与 idle 第 0 帧相同。

## 复核与重建

在本目录执行 python verify.py 可独立解码成品并校验透明边缘、脚底和接点。完整重建依次执行 node render.cjs 和 python pack.py。需要本机 Chrome、Node、Three r180、esbuild、playwright-core、Python 和 Pillow。BODY_MODULES 可指定本地 node_modules 绝对路径，默认查找项目根目录下的 node_modules。仅使用本项目 kurisu3d/runtime/lab.js 和 src 的模型、绑定、步态与着色器。工作缓存输出在 work/，无需分发。

固定正交相机，2 倍超采样，透明无损 WebP。走路取 route 中间匀速两步，额外渲染周期终点验证回环。pack.py 比较无损解码与原帧，计算恒速平移后支撑脚踝相对落地时的最大水平偏差，结果见 verification.json。没有进行宿主集成和实际屏幕性能测试。
