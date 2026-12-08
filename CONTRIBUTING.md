# 贡献与开发纪律

## 环境
Windows + CATIA V6 / 3DEXPERIENCE；.NET Framework 4.8 `csc.exe`（x64/STA）。
构建：`& .\BodyText\Build.ps1`；测试须显式带参数：`& .\BodyText\RunTests.ps1 -NoCatia`（纯逻辑）或 `-WithCatia`（需已登录 CATIA）。

## 铁律
1. 先验证环境再改算法：遇到「收集到 0 个」先写 20~30 行最小探针打印中间状态。
2. 结论分三档：「根因是 X」须有日志/API 读数直接证明；「怀疑 X，验证 Y」；「可能 X」。
3. 每轮自证新代码已加载：编译 → 部署到实际目录 → 看 BuildTag/编译时间。
4. 一次只改一个变量；失败后回到上一步问「哪个假设错了」。
5. 不确定就明说，设计能区分两种可能性的实验。
6. 交付前自己先跑通，不把用户当验证器。

## COM 边界
- 取 Part 用能力探测（MainBody/Bodies/Part），不用 GetType().Name
- 桩对象别叫 Part（会假绿），真机 ActiveObject 是 System.__ComObject
- CATIALength 取 .Value；集合下标从 1 开始；收尾别乱动 Selection
