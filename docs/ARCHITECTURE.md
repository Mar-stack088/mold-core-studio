# 架构说明

- 入口 `_entry.cs` STAThread → `ThisApplication`（ExternalHoleParam.cs）
- `ExternalHoleParam.cs` 主窗体 HubForm + 三张功能卡片；几何逻辑通过 CATIA COM late-binding
- `BodyText/` 文本/曲线/圆孔模块与回归测试；`Placement/` 多点定位（RigidFit 求刚体变换 + 服务 + 动态点对窗体）
- 构建脚本 `BodyText/Build.ps1` 用 .NET Framework 4.8 csc 直接编译所有源文件，不依赖 csproj
- 所有产物只写进当前活动 Part，不自动保存、不改注册表/安装目录
