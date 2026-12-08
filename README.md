# 模芯工坊（Mold Core Studio）

> CATIA V6 / 3DEXPERIENCE 模具内仁设计辅助工具（外部 EXE，C# WinForms + COM）
> 当前版本 R95（2026-12-08）：多点定位升级为动态点对 + 界面重排

附着到正在运行的 CATIA 会话，把模具内仁设计里重复易错的手工步骤做成三张功能卡片。

## 功能

| 卡片 | 作用 |
|---|---|
| **两面闭合（Fix stretching）** | 选同一 Part 内两个面 → 取外边界（自动排除内孔）→ 重绘带公式的矩形草图 → 拉伸成闭合曲面/实体 → 长宽高/圆角挂参数集，改参数即改几何 |
| **圆孔联动** | 选圆 → 生成点 + 圆 + 实体柱替身，圆心 XYZ / 直径 / 深度全参数化；移动点，孔跟随 |
| **多点定位（R95）** | 动态增删点对；每行独立选 A（移动侧）/ B（目标侧）；≥3 对不共线点 Kabsch/SVD 求刚体变换，预览、执行、撤销；执行后锁定编辑，撤销后可改 |

## 环境与构建

- Windows + CATIA V6 / 3DEXPERIENCE（实测 R2025x）；.NET Framework 4.8；x64 + STA
- 首次运行前注册 COM：`DSYAdmRegSrv -set CATIA`
- 可执行文件须放在桌面等正常路径运行（工作区/沙箱路径会因 COM ROT 隔离报 `MK_E_UNAVAILABLE`）

```powershell
# 构建（输出 模芯工坊.R95.exe + 各测试 exe）
& .\BodyText\Build.ps1
# 测试入口一：纯逻辑测试（不连 CATIA，纯命令行）
& .\BodyText\RunTests.ps1 -NoCatia
# 测试入口二：真机测试（需一台已登录 CATIA 的机器，会新建未保存的 3DShape）
& .\BodyText\RunTests.ps1 -WithCatia
# 多点定位界面独立测试（不连 CATIA）
& .\Placement\PairUiTests.exe --preview
# 原生点 UI 测试含在 -WithCatia 组内；它会在 CATIA 里等待人工点选点位后确认
& .\BodyText\NativePointUiTests.exe <模芯工坊.R95.exe> [cancel]
```

测试分两级，按脚本参数切换（见 `RunTests.ps1` 顶部说明）：

| 入口 | 内容 | 是否需要 CATIA |
|---|---|---|
| `RunTests.ps1 -NoCatia` | 纯逻辑：Contour/Frame/PointValidation/RigidFit/SelectionName/SelectionConfirmation | 否 |
| `RunTests.ps1 -WithCatia` | 真机：InPlace（先建 BT_TEST_BASE）→ Diagnostic → Service → Ui(real) → PairUi（界面逻辑）→ NativePointUi | 是（会新建未保存 3DShape；NativePointUi 需人工在 CATIA 确认点位） |

`NativePointUiTests.exe` 由 `-WithCatia` 调用，运行时会在 CATIA 里等待人工在图形区点选定位点并确认，`-NoCatia` 组不含它。它和 `InPlaceTests` 各自新建一个未保存的测试用 3DShape，真机测试后请在 CATIA 里按需关闭（不保存、不改动使用者原零件）。`PairUiTests` 虽在真机组，但本身只测界面增删逻辑，不连 CATIA。
正式编译以 `BodyText/Build.ps1` 为准；仓库不含 `.csproj`，用 `csc.exe` 直接编译，便于脱离 IDE 复现。

## 项目结构

```
ExternalHoleParam.cs          主程序（WinForms 主界面 + CATIA COM 几何逻辑）
_entry.cs                     入口
HoleBoundaryRecognition.cs    复合孔边界识别
BodyText/                     文字/曲线/圆孔相关模块 + 构建与回归测试
Placement/                    多点定位（RigidFit / 服务 / 动态点对界面 / 测试）
docs/                         架构说明（已脱敏）
```

## 已知边界

- 闭合草图按所选面自身坐标系轴对齐，不规则外形只能套外接矩形
- 两个面需近似平行，高度公式才有几何意义；实体变换需 GSO volume result
- 复合孔（腰形、肾形）自动识别未完全接线，部分场景需手工
- 多点定位仅做同一 Part 内几何刚性移动，不扩展到装配 Occurrence
- 改参数后若树报红，跑一次 `MacroSyncParams` 或右键凸台「定义→确认」

## 许可

MIT，见 [LICENSE](LICENSE)。开发纪律见 [CONTRIBUTING.md](CONTRIBUTING.md)。
