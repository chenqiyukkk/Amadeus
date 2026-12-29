# Kurisu 3D 原始素材检查与实现依据

**两份原始 GLB 均可由 Three.js r180 直接解析，都是静态初模。** 建议桌面默认使用 Lite，近距离检查衣褶时再考虑 Lab。两档的脸部网格精度相同。下列数据只描述 [原始素材包](../../art-review/Amadeus-Kurisu/README.md)，不代表后续生成的运行时模型。

## 原文件检查

使用 Node.js 24.12.0 与本机已有的 Three.js 0.180.0，将原文件作为 `ArrayBuffer` 交给 `GLTFLoader.parseAsync`。更新世界矩阵后遍历场景，读取网格、索引、材质和包围盒。另对 GLB 的 JSON/BIN 长度、访问器边界、属性有限值与索引范围做了独立检查。四份原文件的字节数和 SHA-256 均与 [manifest.json](../../art-review/Amadeus-Kurisu/manifest.json) 一致。检查过程未启动窗口或改写素材。

| 原文件 | 字节数 | 顶点数¹ | 三角形 | glTF 网格 / 图元 | Three.js 解析 |
| --- | ---: | ---: | ---: | ---: | --- |
| [Kurisu-Lite.glb](../../art-review/Amadeus-Kurisu/mesh/Kurisu-Lite.glb) | 2,257,900 | 63,105 | 122,218 | 145 / 159 | 通过 |
| [Kurisu-Lab.glb](../../art-review/Amadeus-Kurisu/mesh/Kurisu-Lab.glb) | 10,884,144 | 304,088 | 600,792 | 145 / 159 | 通过 |

¹ 逐图元累加 `POSITION.count`，未按空间位置去重。Lite 比 Lab 少约 79.7% 的三角形，两档都解析为 159 个 Mesh。图元数未减少，实际绘制调用与帧耗时仍需渲染测量。此处只验证了加载和结构，未测试显卡性能或浏览器文件访问策略。

- 两档使用相同的**节点层级**，`nodes` 和 `materials` 数组完全相同。145 个节点均直接挂在场景根下，只有名字和网格引用，没有局部变换或关节层级。Lite 的世界包围盒约从 `(-0.1848, 0.0001, -0.1403)` 到 `(0.1846, 1.6000, 0.1388)` 米，+Y 朝上，鼻尖朝 +Z。直接旋转头部节点会绕模型原点转动，应先设置颈部支点。
- 两档均有 **34 个双面不透明材质**，使用 `KHR_materials_emissive_strength`、`KHR_materials_specular`，未声明必需扩展，无图片和纹理依赖。所有图元都有位置和法线，只有 12 个眉眼线条、嘴、鼻等图元含 `TEXCOORD_0`，不能当作全身 UV 展开。两个眼白各有 18 个零面积三角形，计算面法向或表面采样时应跳过。
- 两档均为**静态模型**，没有 `skins`、`JOINTS_n`、`WEIGHTS_n`、`targets` 或 `animations`，也无 VRM 扩展。两档脸部的顶点位置和索引字节相同，共 40,320 个三角形。其他部位拓扑有差异，不能直接跨档套用顶点权重。

### 关键部位对照

下表按原始 glTF 节点编号，从 0 起计。Three.js 会清理名称中的空格和句点，原名保存在节点的 `userData.name`，例如 `Eye white.001` 对应 `Eye_white001`。10 个多图元节点解析为 Group，包含虹膜与大褂主体。只遍历根下的 Mesh 会漏掉这些部件。[名称处理](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L4414-L4420) · [多图元分组](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L3983-L4010)

| 节点 | 内容 | 处理注意事项 |
| --- | --- | --- |
| 0–4、27–28、89 | 脸、耳、嘴线、鼻、颈 | 嘴是单独的线条，原文件没有口腔或元音形态。 |
| 5–15、16–26 | 左右两组眼白、虹膜、高光、睫线与眉 | 第 7、18 号为虹膜组。闭眼要协调眼白、瞳孔和高光，避免穿出眼睑。 |
| 29–52 | 刘海、后发、鬓发和肩前卷发 | 长发延伸至肩背，转头时须检查衣领和发尾穿插。 |
| 73–76、87–88、104–105 | 整段衣袖、袖边、手掌、衬衣袖口 | 角色右侧 `_R` 对应负 X。袖子没有独立肘节，弯臂需要分配变形权重，并让手指、指甲随手掌运动。 |
| 114 | 大褂主体 | 包含多个图元。衣物遮挡处的人体不完整，大幅度抬臂需要单独检查肩腋部。 |

### Blender 源文件的验证边界

本机 PATH、安装登记、常见程序和便携目录均未发现可用的 Blender 或 Python `bpy`。仅在内存中解压 Zstandard 数据，核对 `BLENDER-v405` 文件头、数据块边界、`DNA1` 和 `ENDB`。**尚未在 Blender 中实际打开、求值修改器或往返导出。** 原包建议使用 Blender 4.5 LTS。

- [Kurisu-Lab.blend](../../art-review/Amadeus-Kurisu/mesh/Kurisu-Lab.blend) 有 149 个对象、133 个网格数据块、12 个曲线数据块、35 个材质、1 台相机和 3 盏灯。未见骨架、形态键或动作数据块。
- [Kurisu-Reference.blend](../../art-review/Amadeus-Kurisu/blender/Kurisu-Reference.blend) 含 4 个对象，唯一的网格是标尺。确认包内 T02、T03、T04 三张原图的完整 PNG 字节均嵌在文件中。这份文件用于对齐三视图。[参考场景说明](../../art-review/Amadeus-Kurisu/blender/README.md)

## 上游实现与许可

1. **Three.js r180** 的加载器依据节点的 `skin` 标记蒙皮网格，根据几何体的形态属性初始化形态权重。缺失的绑定和动作需要单独制作。[内存解析](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L538-L557) · [蒙皮标记](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L2813-L2822) · [网格和形态初始化](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L3921-L3969) · [绑定骨架](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/examples/jsm/loaders/GLTFLoader.js#L4286-L4310)
2. **Khronos glTF 2.0** 的形态目标存储相对原顶点的差量。蒙皮节点引用关节表，顶点的关节索引与权重成对出现。Three.js 的物理材质顶点着色器先应用形态差量，再执行蒙皮。制作脸部形态时使用绑定姿态下的局部坐标，避免重复应用头部变换。[形态差量](https://github.com/KhronosGroup/glTF/blob/748284ce8a88a147e7369ac404963d561a80b44f/specification/2.0/Specification.adoc#L1838-L1859) · [关节与权重](https://github.com/KhronosGroup/glTF/blob/748284ce8a88a147e7369ac404963d561a80b44f/specification/2.0/Specification.adoc#L2018-L2032) · [关节表与逆绑定矩阵](https://github.com/KhronosGroup/glTF/blob/748284ce8a88a147e7369ac404963d561a80b44f/specification/2.0/Specification.adoc#L2094-L2105) · [顶点处理顺序](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/src/renderers/shaders/ShaderLib/meshphysical.glsl.js#L36-L44)
3. **pixiv three-vrm** 的核心模块先更新人形骨架、注视与表情，随后处理节点约束、弹簧骨骼和材质。表情管理器先清掉上帧应用的结果再施加新权重。可借鉴该顺序，减少动作叠加漂移，避免发梢跟随上一帧头部姿态。[VRMCore](https://github.com/pixiv/three-vrm/blob/d381848d37a6342b9e4b0c1dc94a91e0d0b95648/packages/three-vrm-core/src/VRMCore.ts#L72-L82) · [VRM](https://github.com/pixiv/three-vrm/blob/d381848d37a6342b9e4b0c1dc94a91e0d0b95648/packages/three-vrm/src/VRM.ts#L49-L67) · [表情权重](https://github.com/pixiv/three-vrm/blob/d381848d37a6342b9e4b0c1dc94a91e0d0b95648/packages/three-vrm-core/src/expressions/VRMExpressionManager.ts#L215-L243)
4. **细节层级（LOD）切换**使用 r180 的 `LOD.update` 时，框架 以距离除以相机缩放值，用滞回区间避免临界位置反复切换。它切换显示对象，不负责卸载网格或同步两套角色的姿势。固定机位可优先只载入一档。若支持换档，需同步动作进度、表情和呼吸相位。[档位设置](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/src/objects/LOD.js#L108-L138) · [切换策略](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/src/objects/LOD.js#L250-L295)

Three.js（含 GLTFLoader、LOD）和 three-vrm 的仓库许可为 MIT，分发所用代码或实质部分时应保留对应版权和许可声明。glTF 规范文档标注 CC BY 4.0。上述链接固定到本次核对的提交。[Three.js 许可](https://github.com/mrdoob/three.js/blob/0af9729d0c143a86a1d725d6e2c3ad83301f3f34/LICENSE) · [three-vrm 许可](https://github.com/pixiv/three-vrm/blob/d381848d37a6342b9e4b0c1dc94a91e0d0b95648/LICENSE) · [glTF 规范署名](https://github.com/KhronosGroup/glTF/blob/748284ce8a88a147e7369ac404963d561a80b44f/specification/2.0/Specification.adoc#L1-L3)

本次检查的是用户提供的本地素材。原包明确**未附商用或公开再分发授权**，代码许可不能替代角色、模型与参考图的授权。原始参考图、底图工程和图集应保留在私用素材目录。[原包说明](../../art-review/Amadeus-Kurisu/README.md) · [参考图索引](../../art-review/Amadeus-Kurisu/references/sources.csv)
