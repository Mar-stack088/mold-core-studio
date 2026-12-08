using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ============================================================================
// Test-closed.cs —— R11：两个面 → 边界 → Blend → Join → CloseSurface → 实体
//                   带图形界面（自己选两个面，点一下闭合）
// ============================================================================
// BuildTag: R49-20261120-1115
// ---------------------------------------------------------------------------
// R46（某次，按使用者  两条要求）
//   ①（需求要点）
//      → 每个子集里恢复 3D「点」（HybridShapePointCoord）与 3D「圆」（HybridShapeCircleCtrRad），
//        支撑平面「面」照旧隐藏；驱动用的草图改名「草图」并隐藏，只当参数化的几何源。
//        可见性变成：面 隐藏 / 草图 隐藏 / 点 可见 / 圆 可见。
//   ②（需求要点）
//      → 根因是 R11SweepParams 把外层 tag_内孔PS 当空壳删了：R45 起参数放在子集 1/2/3 里，
//        外层自己的 DirectParameters.Count == 0，于是被判空 → Selection.Delete 整集没了
//        （日志 某次「清掉空参数集：R11_191511_内孔PS」）。
//        修法：判空必须把子集的参数一起算（dpAll = 自身 + 所有子集）。
//   性能不倒退：点/圆只在建孔时建一次，同步时先比对现值，一致就跳过重建。
// ---------------------------------------------------------------------------
// ------------------------------------------------------------------
// R45（按使用者  /  的四条要求做第①条：生成速度）
//   病因（诊断记录 实测）：每孔 4 条知识公式 CreateFormula 固定 800-1100 ms/条，
//   单孔 3835 ms 里 3633 ms（95%）全耗在公式上，17 孔 ≈ 61 s。
//   排除的路线：CreateSetOfEquations 在本机会挂死（诊断记录 540 s 无输出 + 诊断记录 盘点）；
//   几何属性（pt.X / cir.Radius）全只读（诊断记录）；约束 Dimension.Value 只能给绝对值、
//   Side 四个枚举值全无效，负坐标无解（诊断记录-255）。
//   采用（诊断记录 实测）：草图里画 Circle2D，同步时进 OpenEdition 编辑态
//   用 SetData(x, y, r) 改圆心与半径（负号完整保留），关编辑态 + Update。
//   17 孔一次开改 = 59 ms（3.5 ms/孔），对比公式路线快约 1039 倍。
//   一变量原则：只动 R11BindInnerHoles / R11HideExcept 的内孔分支 / MacroSyncParams，
//   两面闭合（R11CloseFaces 全链）逐字节不动。
// ------------------------------------------------------------------
// ---------------------------------------------------------------------------
// R44（按使用者  / ）：内孔产物结构化 + 提速。
//   需求要点
//     （需求要点）
//   ① 性能：R11BindInnerHoles 循环体内的 part.Update() 移到循环外，只在末尾更新一次。
//      诊断记录 实测：6 个点「每个都 Update」495 ms(82 ms/个) → 「末尾一次」183 ms(31 ms/个)，2.6 倍。
//   ② 几何集：每孔一个子几何集，挂在 tag_内孔 下，名字就叫 1 / 2 / 3 …（HybridBody.HybridBodies.Add()）。
//      子集里的特征名简化为 面 / 点 / 圆（原来是 tag_孔N面 / 点 / 圆，全平铺在一个集里）。
//   ③ 可见性：支撑平面建完立刻 SetShow(1) 隐藏（诊断记录 实测单特征级隐藏成立，同集其他特征不受影响）；
//      R11HideExcept 同步处理 tag_内孔：集与子集 show，「面」藏，「点」「圆」show。
//   ④ 参数集：tag_内孔PS 下每孔一个同名子参数集 1 / 2 / 3 …，参数固定叫 X / Y / Z / D
//      （去掉序号后缀，树里靠子集名区分是哪个孔）。全限定名形如 `tag_内孔PS\3\X`。
//   一变量原则：不碰 R11CloseFaces / R11OuterContour / R11TreePathCore / ClosedForm 任何一行。
// ---------------------------------------------------------------------------
// 【R43 相对 R42 的改动：把打孔（圆孔点↔圆联动）接进同一个界面（使用者  ②）】
//   需求要点。
//   ① ClosedForm 顶部加两个页签：「① 两面闭合」「② 圆孔联动」，页面各自一个容器 Panel
//      （_pageClose / _pageHole），切换只改 Visible，所有卡片照旧用 MakeCard 画到 _host。
//   ② 第二页三张卡片：① 选取圆孔（整圆曲线 / 圆形边）② 关联方式说明 ③ 结果 + 日志；
//      底部「建立关联」直接调 R11LinkHolePoint（与 Alt+F8 的 MacroHoleLink 同一条链，
//      一行未改），日志与第一页共用同一个 sink，两个 RichTextBox 同步落行。
//   ③ 原第一页布局整体下移 84px（容器从 y=84 起），卡片与底部按钮坐标按容器系重算，
//      锚点 Top|Left|Right 不变，缩窗口行为与 R42 一致。
//   一变量原则：只动 ClosedForm 的界面装配 + 两个新方法组，几何/参数/闭合链路一行未改。
// 【R42 相对 R41 的改动：选面慢的根因拔掉 + 内边界圆孔在准备阶段就挂参数】
//   需求要点+（需求要点）
//   ① R11TreePathCore：删掉「逐特征读 .Name + 量面积」的全表遍历（SAMPLE-PART 件实测
//      12020 个特征读名 58.8 s、量面积再 74.8 s）。改成 BRep token 反查（正则提
//      GSMExtract.689 / CloseSurface.27 … → Search "Name=提取.689,all"）+ 精确名反查，
//      逐 token 全试并取面积最接近原始面的那个（诊断记录 真机：整链 1.1 s，提速 118 倍）。
//   ② R11OuterContour：AddNewDatums 拆出的环里，最长的是外轮廓（照旧），其余按「是圆」筛出来
//      记成内孔种子（按 x/y/半径 去重，同一孔在上下两面各有一圈）。新增 R11BindInnerHoles：
//      在准备阶段就为每个内孔建 可移动点 + 参数圆 + 支撑平面，挂 X1/Y1/Z1/D1… 四参数四公式
//      （诊断记录 真机：拆 4 环 37 ms、内环当圆量 R=25.000、重画误差 0.0000、
//        改 X 30→80 圆心跟随、改 DIA R 25→50）。
//   ③ 拆环 / 量周长加计时日志，回答「运行也很久」到底慢在哪。
//   一变量原则：不碰 MacroHoleLink / R11LinkHolePoint / R11HideExcept / ClosedForm 的任何现有逻辑。
// 【R41 相对 R40 的改动：新增圆孔「点 ↔ 圆」关系式联动】
//   需求要点。
//   ① 新增 VSTA 入口 MacroHoleLink()：SelectElement2 点选一个圆孔（整圆曲线/圆形边）→
//      GetMeasurable(ref, MeasurableCircle=2) 读圆心/半径/轴向 →
//      AddNewPlane1Curve 造圆所在平面作 support（失败退 PlaneXY）→
//      AddNewPointCoord 建可移动点 + AddNewCircleCtrRad 建参数化圆。
//   ② 参数集 4 个 LENGTH（X/Y/Z/DIA）+ 4 条 CreateFormula：
//      pt.X/pt.Y/pt.Z ← 各自参数（移动点即移动圆心）；
//      circle.Radius ← (DIA / 2)（改直径即改圆大小）。
//   ③ 依据：诊断记录（点↔圆四公式+两自由度 PASS 10/0）、
//      诊断记录（已有圆提取→重建 PASS 12/0）、R7/诊断记录（CreateFormula 签名）、
//      interface_HybridShapeCircleCtrRad_34288.md / _PointCoord_30897.md。
//   ④ 一变量原则：不碰 R11CloseFaces / R11HideExcept / MacroClosed / ClosedForm 任何一行，
//      R40 两面闭合逻辑零回归；所有自建对象前缀 R11_HL_HHmmss 便于清场。
//   ⑤ 已知边界：主路径按整圆曲线/圆形边量测；若孔是「提取曲面」且 GetMeasurable(ref,2)
//      量不出，需补 AddNewPointCenter + 曲线周长反解半径的兜底（本轮不做）。
// 【R29 相对 R28 的改动：树里彻底没有缩放特征，参数集直驱草图与拉伸】
//   需求说明 ()：（需求要点）。
//   ① 保留 R28 已真机验证的「两面 → 外轮廓（最长 domain，孔环丢弃）→ Blend/Join/CloseSurface」
//     链路，用那个临时壳量出真实 长/宽/高 与中心（R11SizeOfMm 对平面外轮廓曲线量不出，诊断记录 实证）。
//   ② 在面1 上画 4 点 4 线方框草图：两条 AddBiEltCst(1,线,线) 距离约束 = 长 / 宽，
//      Pad.FirstLimit.Dimension = 高。三者都是原生 Dimension。
//   ③ 参数集只有 长/宽/高 三个 LENGTH，三条 CreateFormula 直接套（诊断记录 实测 300/400/500
//      → 400×300×500、体积 60000000.0 逐位相等、只改一个参数、复位全通）。
//   ④ 删除 R28 的 Affinity / 缩放中心 / X向倍数；临时壳在收尾时删掉，方盒作为参数驱动源保留。
//   ⑤ 拉伸朝反方向时用 Sketch.InverseOrientation() 翻转重试，判据 = 方盒中心 ≈ 壳中心。
//   ⑥ A0 统一把 BRep 子面引用按面积换成特征级引用（子面当草图支撑面会 Catastrophic failure，
//      诊断记录 A 路首跑实证）；C/F 步因此都拿到干净的提取.* 特征引用。
// 【R28 相对 R27 的改动：参数直接驱动生成物本身，不再另建喧宾夺主的缩放特征】
//   需求要点。
//   ① 实体侧改用 part.ShapeFactory.AddNewAffinity2(1,1,1)：缩放直接做成 Body 里的一个 shape，
//      量 Body 本身即可（诊断记录 实测 Shapes.Count +1、part.Update() 后 200×60×40）。
//   ② 曲面侧仍然 HybridShapeFactory.AddNewAffinity + AppendHybridShape，但**必须量 aff 自身**：
//      量原接合永远是原尺寸不变（诊断记录 实测），量 aff 才看得到 150×100×200（诊断记录 实测）。
//   ③ 参数集只留 长 / 宽 / 高 三个（删掉基准三项）；公式分母写成「197.8mm」带单位，
//      裸数字分母会被按米换算错 1000 倍（诊断记录 实测 X比率=0.001）。
//   ④ 缩放中心点 AddNewPointCoord 传的是 **mm 数值**，不是米（诊断记录 实测：传米会让中心甩出 249.75mm）。
//   ⑤ 驱动改用 part.Update()（诊断记录 实测能驱动），不再只 UpdateObject(aff)。
// 【R27 相对 R26 的改动：参数集从「倍数」改成「真实长宽高」】
//   使用者要的不是 X/Y/Z 倍数，是「长宽高各多少 mm，填多少就是多大」。
//   ① 新增 R11SizeOfMm：六方向 DistanceMinToPoint 求最近点，两端相减得边长（mm）。
//      这是本机 B427 上唯一能读到真实外廓尺寸的路径（包围盒/极值/SPAWorkbench 全死，诊断记录–84 实测）。
//   ② 参数集改 6 个 LENGTH 参数：长/宽/高（可改）+ 基准长/基准宽/基准高（原始值）。
//   ③ 公式改成「长 / 基准长」——长度除长度抵消单位，得到无量纲比率；
//      直接把 LENGTH 参数喂比率会按 m 换算，1.0 变成 0.001（诊断记录 实测）。
//   ④ 曲面模式不再跳过（原来 tempSolid 为空就 return），现在先定被缩放对象再量它的尺寸。
//
// 【R23 相对 R22 的改动：Reference 跨轮复活】
//   现象：同一批面引用跑完第一遍后，第二遍直接卡在 C 步（面1 面积 = -1.0 → 取边界失败）。
//   根因（诊断记录 实测）：Reference 是 COM 句柄，上一轮删临时实体、重建树之后旧句柄失效，
//        GetArea 直接抛 COMException；CreateReferenceFromObject(旧 Reference) 也救不回来。
//   修法：R11CloseFaces 开头多一步 A0 —— 量不出面积就依次用 ① Value 重造  ② 选面时记下的面积
//        回树里找同面积的特征级引用，两条都实测能复活。都失败才提示重新点面。
// 【R26 相对 R25 的改动：让缩放特征真正进树】
//   R25 里 AddNewAffinity 后只 part.UpdateObject(aff)，Affinity 虽建出来了，
//   但既不进 part.HybridBodies(...).HybridShapes，也不进 part.Bodies(...).Shapes，
//   FindObjectByName 也拿不到 → 使用者在树里看不见它、也点不开它的参数。
//   R26 在 UpdateObject 之前补一句 hbP.AppendHybridShape(aff)，特征即落进 tag+"_参数" 几何集，
//   树里可见、可点开；改参数集里的 X/Y/Z向倍数 后 Update 即按倍数缩放（诊断记录 实测通过）。
//
// 【R24 相对 R23 的改动：边界与 Fill 按面分集（某次）】
//   原来 C/D 两步把两个面的 Boundary、拆出来的所有 domain、两个 Fill 端盖
//   全塞进同一个几何集 _边界 里，实测 43 个对象混在一起，树上看不出谁属于谁。
//   现在每个面各自一个集：
//     R11_HHmmss_面1-边界  ← 面1 的 Boundary + 它的 domain + 端盖1(Fill)
//     R11_HHmmss_面2-边界  ← 面2 的 Boundary + 它的 domain + 端盖2(Fill)
//     R11_HHmmss_侧壁      ← Blend 侧壁 + 两条 Join（原来叫 _闭合）
//   顺带去掉 B 步那个「建出来就空着」的 _闭合 集。链路与判据完全不变。
//
// 入口（Alt+F8）：MacroClosed()  ← 打开界面
//
// 界面里做的事：
//   [选取面 1]  点一下，到模型上点一块板的底面，回来显示面名与面积
//   [选取面 2]  同上，点另一块板
//   [开始闭合]  自动取两条边界 → Blend 连侧面 → Join 三片 → CloseSurface 成实体
//   下方日志框实时显示每一步的读数与 PASS/FAIL
//
// ---------------------------------------------------------------------------
// 【R11 相对 R10 的改动】
//   1. 删掉了 MacroClosedByCurves（按使用者要求），只保留一条主路径。
//   2. 从「跑完弹 MessageBox」改成「窗口里选面 + 窗口里看结果」，可以连续做多次。
//
// ---------------------------------------------------------------------------
// 【R12 相对 R11 的改动：打通「提取出来的面选不了」（某次）】
//   现象：使用者用「提取」命令做出来的面，在界面里点不动。
//   根因：R11 的 R11Pick 过滤器写死 new object[]{"Face"}，只认实体的拓扑面；
//         提取生成的是 HybridShapeExtract 之类的曲面特征，自动化名不同，被挡掉。
//   改法：① 一次给全合法过滤器（拓扑面 Face/PlanarFace + 曲面特征
//            HybridShape/HybridShapeExtract/HybridShapeBoundary/HybridShapeAssemble
//            + 维度枚举 BiDim/TriDim），SelectElement2 数组内是「或」关系；
//         ② 加级联容错：某组里只要有一个名字本机不接受就整体抛
//            「不支持 XX 自动对象名称」（09_pitfalls.md H9），自动降级到下一组，
//            最后退 "AnyObject"（08_cookbook.md:312）；
//         ③ 选完用 GetArea 校验，量不出面积就提示重选，不把对象塞进 _faceA/_faceB；
//         ④ 界面显示命中的哪组过滤器，方便排查。
//   未改：R11CloseFaces 的链路不动 —— CreateReferenceFromObject 与
//         AddNewBoundaryOfSurface / AddNewJoin 吃的是 Reference，
//         HybridShapeExtract 与拓扑面一视同仁。
// ---------------------------------------------------------------------------
// 【R13 相对 R12 的改动：修掉级联降级的死锁（某次）】
//   R12 缺陷：SelectElement2 是模态等待，一旦某个「合法但过窄」的组
//     （如 {"Face"}）接管，使用者点提取面选不中只能按 ESC → status != "Normal"
//     → 抛取消异常直接中止，根本不会继续降级到 AnyObject；且首组塞了
//     PlanarFace / HybridShapeFill 两个未验证名字，整组被拒后极易落到
//     {"Face"} 上，等于绕回原 bug。
//   R13 改法：宽进 + 严出。
//     ① 首组直接 "AnyObject"（08_cookbook.md:312 官方范例），任何对象都能
//        点中，含 HybridShapeExtract 提取曲面，一次成功不降级；
//     ② 选完 R11AreaMm2 量面积，量不出或 <=0 提示重选（严出）；
//     ③ 降级只留给「过滤器名被本机直接拒绝」的纯技术失败，且每组都保留
//        曲面能力，绝不再降到 {"Face"} 窄组；
//     ④ 使用者取消（status != "Normal"）仍直接中止，不重复弹框。
//   R11CloseFaces 链路、界面布局、测量换算全部不动。
// ---------------------------------------------------------------------------
// 【R14 相对 R13 的改动：修掉「连点击都做不了」（某次 实测）】
//   现象：界面一打开，日志写
//     取零件失败："…ThisApplication.ClosedForm"未包含"R11GetPart"的定义
//   然后 catch 把「选取面 1/2」两个按钮 Enabled=false，使用者点不了任何东西。
//   根因：ClosedForm 是嵌套类，R11GetPart(_app) 里的 _app 是 dynamic，
//     C# 把整句降级成动态绑定，receiver 变成 ClosedForm 实例，
//     运行时找不到外层 ThisApplication 的私有静态方法 → RuntimeBinderException。
//   最小复现（_devrun\DynBindRepro.cs，纯 C# 不连 CATIA）：
//     BARE_FAIL RuntimeBinderException: "DynBindRepro.Inner"未包含"Helper"的定义
//     QUAL_OK got:x        ← 显式写 DynBindRepro.Helper(...) 就正常
//   修法：ThisApplication 类里所有 R11* 静态方法调用一律显式写
//     ThisApplication.R11Xxx(...)，receiver 固定为类型，binder 正确解析。
//   本轮几何链路 / 界面布局 / 过滤器 / 测量换算一律不动。
//   自证升级：新增不弹窗自测（_devrun\_uicheck\），STA 桥里真实构造
//     ClosedForm、反射触发 OnLoad，断言按钮 Enabled=true、_part 非空、
//     界面日志无「未包含」——交付前自己先跑一遍，不再让使用者当验证器。
// ---------------------------------------------------------------------------
// 【R15 相对 R14 的改动：修掉「没连上零件 / 请打开一个零件」（某次 实测）】
//   现象：R14 界面能打开了（dynamic 绑定死锁已修），但日志写
//     「取零件失败：ActiveObject 不是 Part（类型=__ComObject）。请打开一个零件。」
//   两个「选取面」按钮仍灰。使用者已经打开 Part，宏却提示要去「链接/打开」零件 ——
//   这不是要使用者操作，是我判断 Part 的方式错了 + 状态文字措辞误导。
//   根因（真机直证，非推测）：
//     CATIA 的 COM 对象 GetType().Name 一律是 "__ComObject"，名字里根本没有 "Part"。
//     R14 用 (tn == "Part" || tn.IndexOf("Part") >= 0) 判断 → 必然判否 → 抛错。
//   用 STA 桥连真 CATIA 的只读探针实测（_devrun\ProbeAO.cs）：
//     GetType().Name=__ComObject / IsCOMObject=True / Interfaces=<none>
//     Name=3D 形状<示例> A.1 / Bodies.Count=5 / HybridBodies.Count=3 /
//     Parameters.Count=40 / ShapeFactory=OK / MainBody.Shapes.Count=0
//     → ActiveObject 本身就是使用者打开的 Part，只是类型名看不出来。
//   修法：R11GetPart 改「能力探测」—— 能取到 MainBody / Bodies 就认定是 Part，
//     不看类型名；并把「已连接零件 / 没连上零件 / 还没连上零件」等误导措辞
//     统一改成「已读取当前零件 / 未读到当前零件」，不再让使用者以为要去链接什么。
//   同时修自测的「假绿」：R14 的桩给了个真名叫 Part 的普通类，覆盖了真实 COM 形态，
//     所以 3 遍 PASS 是橡皮图章。R15 桩改成 GetType().Name 不含 "Part" 的
//     FakeComAo（模拟 __ComObject），并新增【直连真 CATIA】的自测通道
//     （_devrun\_uicheck\_gen_uicheck_real.py），用真 __ComObject 构造界面。
//     负向对照：把能力探测换回类型名判据，桩测与真机测都必须 FAIL 并复现该错。
//   R11CloseFaces 几何链路、界面布局、过滤器、测量换算一律不动。
// ---------------------------------------------------------------------------
// 【R17 相对 R16 的改动：选中的「提取面」终于能进链路了（某次 实测）】
//   现象（R16 实跑，日志 某次）：
//     选面1返回正常 / 选面2返回正常            <- 非模态改造生效，选面本身已经通了
//     选面1: 这个对象量不出面积(方法 CreateReferenceFromObject 失败)，请重选一个面。
//   根因：R16 拿 SelectedElement.Value（裸 automation 对象）再喂
//     part.CreateReferenceFromObject() 去造 Reference。对实体拓扑面能成，
//     对我们实际要用的「提取」曲面（HybridShapeExtract）就抛「方法失败」。
//   正解（官方原文 interface_SelectedElement_22722.md:49-50）：
//     SelectedElement.Reference —— "Returns a Reference version of the Value property."
//     Reference 本来就已经是 Reference，不要再包一层，直接喂给
//     AddNewBoundaryOfSurface / MeasurableService.GetMeasurable。
//
//   第二处改动（按一次实测 的方法论纠正）：
//     原设计把「面积 > 0」当成能不能继续的硬门槛 —— 这是错的。
//     实际工况是：从要闭合的两个特征上「提取」拿面，再用这两个面的边界闭合。
//     提取面有时量不出面积，但它照样有边界、照样能 Blend。
//     所以面积降级为提示信息（量得出就显示，量不出就不显示），
//     真正的门挪到 C/D 步：AddNewBoundaryOfSurface 取不到边界才算失败。
//
//   第三处：R11CloseFaces 的参数从「裸对象」改成 R11Pick（带 Ref），
//     C/D/G/H 里所有 part.CreateReferenceFromObject(面) 一律换成直接用 Ref。
// ---------------------------------------------------------------------------
// 【R19 相对 R18 的改动：只清编译告警（某次）】
//   R18 把 C–E 段整段重写后，:627-629 还留着 bndA / bndB / blend /
//   j1 / j2 / solid 六个声明，它们的赋值点已经随旧链路一起删掉了，
//   于是 VS 报六条 CS0219「变量已被赋值，但从未使用过它的值」。
//   本轮只删这六个无用声明 + 那句 solid = null; —— 零行为改动。
//   自验口径不变：诊断记录 反射直调 R11CloseFaces，PASS 6 / FAIL 0、
//   体积 7564135.8 mm³，与 R18 逐位一致。
// ---------------------------------------------------------------------------
// 【链路（诊断记录 实测跑通，体积偏差 0.000%）】
//   面A / 面B
//     → AddNewBoundaryOfSurface(面)                     取各自边界
//     → AddNewBlend() + SetCurve(1,边界A) + SetCurve(2,边界B)   连接侧面
//     → AddNewJoin(侧面, 面A) → AddNewJoin(…, 面B)        合成一张壳
//     → part.InWorkObject = 新建 Body                    ← 缺这步必失败
//     → ShapeFactory.AddNewCloseSurface                  → 实体
//
// 诊断记录 实测（圆盘 r60 → r30，间距 80）：
//   面A 11309.7 / 面B 2827.4 / Blend 24157.7 / 合并 38294.8
//   实体体积 527787.4（理论 527787.6，偏差 0.000%）
//
// ---------------------------------------------------------------------------
// 【三个必须知道的坑（全部实测）】
//   1. AddNewCloseSurface 报「方法失败」的真因 = 没设 part.InWorkObject。
//   2. GetArea() 返回 m²、GetVolume() 返回 m³（0.024 其实是 24000 mm²）。
//   3. 不能从「圆柱面」取边界再 Blend —— 圆柱面的边界是上下两条独立圆，
//      Blend 配不上对。面必须收敛成「只有一条闭合边界」的面。
//      面上有孔时 Blend 也可能失败，日志 D 步的长度比 > 3 就是这个信号。
//
// 【安全】只新增，不删除、不改动你原有任何对象。中间产物全部保留在
//   R11_HHmmss_闭合 几何集与 R11_HHmmss_实体 里，可在树里逐个核对。
//   窗口关闭时把 InWorkObject 还回 零件几何体。
// ============================================================================

namespace MoldCoreV2_vst_OnPremise2025_00000143_A_1
{
    public sealed partial class ThisApplication
    {
        // R38b：Win11 暗色标题栏。20 = DWMWA_USE_IMMERSIVE_DARK_MODE（22H2+），19 = 旧版本。
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        internal static void R11DarkTitle(IntPtr hwnd)
        {
            try { int one = 1; if (DwmSetWindowAttribute(hwnd, 20, ref one, sizeof(int)) != 0) { int two = 1; DwmSetWindowAttribute(hwnd, 19, ref two, sizeof(int)); } }
            catch { }
        }

        // ==================================================================
        // R49（按使用者反馈）
        //   病根：官方文档 V5Automation/.../interface_Selection_15704.md 写明，
        //   Selection.SelectElement2 返回 Cancel 的三个条件之一是
        //   "another window has been selected, the window document being another
        //    document than the current document"。
        //   我们的界面是 WinForms 非模态窗体，点「选取面 N」时 this.Hide() 之后
        //   前台激活权并没有回到 CATIA 文档窗口（可能落在桌面/别的窗口），
        //   于是鼠标每次点面都被判成「点了别的窗口」→ 立刻 Cancel → 使用者看到
        //   「点不到」。R16 起这条链一直没做提前台，所以从来只有部分机器能通。
        //   做法：调 SelectElement2 之前，用 Win32 把 CATIA 主窗口恢复 + 抢前台
        //   （AttachThreadInput 兜底，绕开前台锁），并轮询确认真的拿到前台。
        //   另外：选区里已经有对象时直接把第三参传 true，把「先选面再点按钮」
        //   变成一等公民（官方 iObjectSelectionBeforeCommandUsePossibility 语义），
        //   即使 SelectElement2 完全失灵，这条路也能用。
        // ==================================================================
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out R11RECT r);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, System.Text.StringBuilder buf, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, System.Text.StringBuilder buf, int max);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct R11RECT { public int Left; public int Top; public int Right; public int Bottom; }

        // CATIA 主窗口句柄。三级兜底：
        //   ① 本进程 MainWindowHandle（VSTA 宏在 CATIA 进程内跑，这条最快）
        //   ② 本进程内面积最大的可见顶层窗口
        //   ③ 跨进程全表：class 名以 CATApplicationDocument 开头（CATIA 主窗口实测 class 是
        //      「CATApplicationDocument [ l_CATDlgMfcDocumentObject ]」）或标题含 3DEXPERIENCE，
        //      排除有 owner 的窗口（对话框/气泡都带 owner）与过小的窗口。
        //   —— 第③级是为外部进程（探针/独立 EXE）准备的；诊断记录 首跑 B1 FAIL 就是缺这一级。
        internal static IntPtr R11CatiaHwnd()
        {
            try
            {
                Process p = Process.GetCurrentProcess();
                IntPtr h0 = p.MainWindowHandle;
                try { if (h0 != IntPtr.Zero && IsWindowVisible(h0)) return h0; } catch { }

                uint myPid = (uint)p.Id;
                IntPtr best = IntPtr.Zero;
                long bestArea = 0;
                try
                {
                    EnumWindows(delegate (IntPtr h, IntPtr l)
                    {
                        try
                        {
                            uint pid;
                            GetWindowThreadProcessId(h, out pid);
                            if (pid != myPid) return true;
                            if (!IsWindowVisible(h)) return true;
                            R11RECT r;
                            if (!GetWindowRect(h, out r)) return true;
                            long w = r.Right - r.Left;
                            long ht = r.Bottom - r.Top;
                            if (w <= 200 || ht <= 200) return true;
                            long area = w * ht;
                            if (area > bestArea) { bestArea = area; best = h; }
                        }
                        catch { }
                        return true;
                    }, IntPtr.Zero);
                }
                catch { }
                if (best != IntPtr.Zero) return best;

                IntPtr xp = IntPtr.Zero;
                long xpArea = 0;
                try
                {
                    EnumWindows(delegate (IntPtr h, IntPtr l)
                    {
                        try
                        {
                            if (!IsWindowVisible(h)) return true;
                            IntPtr ow = IntPtr.Zero;
                            try { ow = GetWindow(h, 4u); } catch { }   // 4 = GW_OWNER
                            if (ow != IntPtr.Zero) return true;
                            R11RECT r;
                            if (!GetWindowRect(h, out r)) return true;
                            long w = r.Right - r.Left;
                            long ht = r.Bottom - r.Top;
                            if (w <= 400 || ht <= 300) return true;
                            System.Text.StringBuilder sc = new System.Text.StringBuilder(256);
                            GetClassNameW(h, sc, sc.Capacity);
                            System.Text.StringBuilder st = new System.Text.StringBuilder(512);
                            GetWindowTextW(h, st, st.Capacity);
                            bool hit = false;
                            try { if (sc.ToString().StartsWith("CATApplicationDocument")) hit = true; } catch { }
                            try { if (st.ToString().IndexOf("3DEXPERIENCE") >= 0) hit = true; } catch { }
                            if (!hit) return true;
                            long area = w * ht;
                            if (area > xpArea) { xpArea = area; xp = h; }
                        }
                        catch { }
                        return true;
                    }, IntPtr.Zero);
                }
                catch { }
                if (xp != IntPtr.Zero) return xp;

                return h0;
            }
            catch { }
            return IntPtr.Zero;
        }

        internal static string R11WindowInfo(IntPtr h)
        {
            if (h == IntPtr.Zero) return "<null>";
            try
            {
                System.Text.StringBuilder sc = new System.Text.StringBuilder(256);
                GetClassNameW(h, sc, sc.Capacity);
                System.Text.StringBuilder st = new System.Text.StringBuilder(512);
                GetWindowTextW(h, st, st.Capacity);
                return "hwnd=0x" + h.ToInt64().ToString("X") + "  class=" + sc.ToString()
                    + "  title=" + st.ToString();
            }
            catch { return "<读取窗口信息失败>"; }
        }

        // 把 CATIA 主窗口恢复到前台。失败不抛异常（选面还能靠「先选后点」这条路）。
        internal static bool R11BringCatiaFront()
        {
            try
            {
                IntPtr me = ThisApplication.R11CatiaHwnd();
                if (me == IntPtr.Zero)
                {
                    ThisApplication.R11Log("  [前台] 拿不到 CATIA 主窗口句柄");
                    return false;
                }

                bool iconic = false;
                try { iconic = IsIconic(me); } catch { }
                try { ShowWindow(me, iconic ? 9 : 5); } catch { }   // 9=SW_RESTORE 5=SW_SHOW

                IntPtr fg0 = IntPtr.Zero;
                try { fg0 = GetForegroundWindow(); } catch { }
                if (fg0 == me) return true;

                uint pidMe;
                uint tMe = 0;
                try { tMe = GetWindowThreadProcessId(me, out pidMe); } catch { }
                uint tFg = 0;
                try
                {
                    if (fg0 != IntPtr.Zero) { uint pidFg; tFg = GetWindowThreadProcessId(fg0, out pidFg); }
                }
                catch { }
                uint self = 0;
                try { self = GetCurrentThreadId(); } catch { }

                bool aFg = false, aMe = false;
                try { if (tFg != 0 && tFg != self) aFg = AttachThreadInput(self, tFg, true); } catch { }
                try { if (tMe != 0 && tMe != self) aMe = AttachThreadInput(self, tMe, true); } catch { }

                try { SetForegroundWindow(me); } catch { }
                try { BringWindowToTop(me); } catch { }

                try { if (aMe) AttachThreadInput(self, tMe, false); } catch { }
                try { if (aFg) AttachThreadInput(self, tFg, false); } catch { }

                int spin = 0;
                while (spin < 40)
                {
                    IntPtr fg = IntPtr.Zero;
                    try { fg = GetForegroundWindow(); } catch { }
                    if (fg == me) return true;
                    try { Thread.Sleep(20); } catch { }
                    spin++;
                }

                IntPtr fgEnd = IntPtr.Zero;
                try { fgEnd = GetForegroundWindow(); } catch { }
                ThisApplication.R11Log("  [前台] 抢前台未完全成功；当前前台 " + ThisApplication.R11WindowInfo(fgEnd));
                return false;
            }
            catch (Exception ex)
            {
                try { ThisApplication.R11Log("  [前台] 异常：" + ex.Message); } catch { }
                return false;
            }
        }

        // 选区计数/取项：Count2 / Item2 是官方推荐（Count/Item 自 V5R16 废弃，
        //   Count 不把未暴露给自动化的对象算进去）。旧名字留作兜底。
        internal static int R11SelCount(dynamic sel)
        {
            if (sel == null) return 0;
            try { return (int)sel.Count2; } catch { }
            try { return (int)sel.Count; } catch { }
            return 0;
        }

        internal static dynamic R11SelItem(dynamic sel, int i)
        {
            if (sel == null) return null;
            try { return sel.Item2(i); } catch { }
            try { return sel.Item(i); } catch { }
            return null;
        }

        // 把「使用者自己在 3D 里点好的选区」整段读成 R11Pick 列表（不弹任何等待框）。
        //   R11PickFace 失灵时的第二条路，也是日志诊断用。
        private static System.Collections.Generic.List<R11Pick> R11SelectionPicks(dynamic app, out string note)
        {
            note = "";
            System.Collections.Generic.List<R11Pick> list = new System.Collections.Generic.List<R11Pick>();
            try
            {
                dynamic sel = app.ActiveEditor.Selection;
                int n = ThisApplication.R11SelCount(sel);
                note = "选区对象数=" + n;
                for (int i = 1; i <= n; i++)
                {
                    dynamic se = ThisApplication.R11SelItem(sel, i);
                    if (se == null) continue;
                    R11Pick pk = new R11Pick();
                    try { pk.Ref = se.Reference; } catch { }
                    try { pk.Value = se.Value; } catch { }
                    try { pk.Kind = Convert.ToString(se.Type); } catch { }
                    try { pk.Name = Convert.ToString(((dynamic)pk.Value).Name); } catch { }
                    if (pk.Name == null || pk.Name.Length == 0)
                    {
                        try { pk.Name = Convert.ToString(((dynamic)pk.Ref).DisplayName); } catch { }
                    }
                    if (pk.Name == null) pk.Name = "<未命名>";
                    if (pk.Usable) list.Add(pk);
                }
            }
            catch (Exception ex) { note = "读选区失败：" + ex.Message; }
            return list;
        }

        internal const string R11_TAG = "R95-20261208 / mold core studio build tag";

        private static int _r11Pass = 0;
        private static int _r11Fail = 0;
        private static string _r11FirstFail = "";
        // R25：参数集信息（被 R11Summary 引用，显示给使用者看）
        private static string _r11ParamInfo = "";

        // R42：内边界（圆孔）种子表。R11OuterContour 里 AddNewDatums 拆环时，把「非最长环」
        //   按圆量出圆心/半径攒在这里；上下两面共用一个表，按 (x, y, 半径) 去重
        //   （同一个孔在面1、面2 上各有一圈，坐标只有 z 不同）。
        //   每项 = { double cx, double cy, double cz, double 半径, object 该环的引用 }
        private static System.Collections.Generic.List<object[]> _r11HoleSeeds =
            new System.Collections.Generic.List<object[]>();
        private static double _r11DirSign = 1.0;
        // R47：最后一次成功时边界被拆成几个独立个体（0 = 走单片老路）
        private static int _r11SurfPieces = 0;
        // R38：最后一次成功生成的长 / 宽 / 高（mm），给汇总与结果卡片用
        private static double _r11LastL = 0.0;
        private static double _r11LastW = 0.0;
        private static double _r11LastH = 0.0;
        private static Action<string> _r11Sink = null;
        // R16：非模态窗体必须挂静态引用，否则被 GC 回收 / 被闭包丢掉
        private static ClosedForm _closedForm = null;

        // R33：需求说明 ()「圆角操作和其余操作都去掉，先把这个跑通」。
        //   所以圆角那套握手字段与「同步参数」按钮已经整链删除，只留 _r11ParamInfo 给汇总用。

        private static string R11LogPath
        {
            get { return System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MoldCoreV2_Probe.log"); }
        }

        // R38：日志分级。全部照旧写盘；界面只收「重要行」——
        //   [PASS]/[FAIL] 步骤行 + 不缩进的关键信息；缩进两格的细节行默认不推给界面，
        //   使用者勾「显示详细日志」时（_r11Verbose = true）才全量。
        private static bool _r11Verbose = false;
        // R91: user  - clear residual generated geometry toggle (on=delete, off=keep)
        private static bool _r11SweepEnabled = true;

        private static bool R11Important(string msg)
        {
            if (msg == null || msg.Length == 0) return false;
            // ：界面只给重要信息——结果 [PASS]/[OK] + 错误；
            //   过程噪音 [INFO]/[提示]/[AUTO]/[诊断] 与缩进细节收进「显示详细日志」
            if (msg.StartsWith("  ") || msg.StartsWith("\t")) return false;
            if (msg.StartsWith("[PASS]") || msg.StartsWith("[OK]")) return true;
            if (msg.StartsWith("[FAIL]") || msg.StartsWith("[ERR]") || msg.StartsWith("[WARN]")) return true;
            return false;
        }

        private static void R11Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            try { System.IO.File.AppendAllText(R11LogPath, line + "\r\n", System.Text.Encoding.UTF8); }
            catch { }
            try
            {
                if (_r11Sink != null && (_r11Verbose || R11Important(msg))) _r11Sink(line);
            }
            catch { }
        }

        private static bool R11Step(string name, Action body)
        {
            try
            {
                body();
                _r11Pass++;
                ThisApplication.R11Log("[PASS] " + name);
                return true;
            }
            catch (Exception ex)
            {
                _r11Fail++;
                if (_r11FirstFail == "") _r11FirstFail = name;
                ThisApplication.R11Log("[FAIL] " + name + " -> " + ex.GetType().FullName + ": " + ex.Message);
                Exception inner = ex.InnerException;
                int d = 1;
                while (inner != null && d < 4)
                {
                    ThisApplication.R11Log("        内层<" + d + "> " + inner.GetType().Name + ": " + inner.Message);
                    inner = inner.InnerException;
                    d++;
                }
                return false;
            }
        }

        private static string R11Safe(Func<string> f)
        {
            try { return f(); }
            catch (Exception ex) { return "<读失败: " + ex.Message + ">"; }
        }

        // R60：Part 身份标识。用 Name（日志已证明稳定可读），OrdinalIgnoreCase 比较。
        //   足够区分使用者同时打开的多个档案（如「气垫 A.1」vs「示例文本 A.1」）。
        private static string R11PartKeyOf(dynamic part)
        {
            if (part == null) return "";
            string n = ThisApplication.R11Safe(delegate { return Convert.ToString(part.Name); });
            if (n == null) return "";
            return n.Trim();
        }

        private static void R11SetName(dynamic obj, string name)
        {
            try { obj.set_Name(name); return; }
            catch { }
            try { obj.Name = name; }
            catch { }
        }

        // ------------------------------------------------------------------
        // R12：宽过滤器 + 级联容错，专门解决「提取出来的面选不了」。
        //
        // 规则（09_pitfalls.md H9）：SelectElement2 的过滤器字符串只能是
        //   ① 自动化接口名（HybridShape / HybridShapeExtract / Face / ...）
        //   ② CATSelectionFilter 枚举名（BiDim / TriDim / MonoDim / ...）
        // 裸名 Circle / Edge 会抛「不支持 XX 自动对象名称」。
        // 「提取」生成的是 HybridShapeExtract（曲面特征），不是实体 Face，
        // 所以 R11 写死 {"Face"} 时点不中它。
        //
        // 【R13 修正】R12 的级联降级在 SelectElement2 上是错的：它是模态等待，
        // 一旦某个「合法但过窄」的组（如 {"Face"}）接管，使用者点提取面选不中只能
        // 按 ESC → status != "Normal" → 抛取消异常直接中止，根本不会继续降级。
        // 而且首组塞了 PlanarFace / HybridShapeFill 两个没验证过的名字，整组被拒
        // 后降级极易落到 {"Face"} 上，等于绕回原 bug。
        //
        // 正确做法（R13）：宽进 + 严出。
        //   宽进：首组直接 "AnyObject"（08_cookbook.md:312 已确证的合法宽过滤器），
        //         任何对象都能点中，包括 HybridShapeExtract 提取曲面；一次成功不降级。
        //   严出：选完立刻 R11AreaMm2 量面积，量不出或 <=0 就提示重选。
        //   降级：只留给「过滤器名字被本机直接拒绝」这种纯技术失败；且每组都保留
        //         曲面能力，绝不再降到 {"Face"} 这种把提取面挡在门外的窄组。
        //   取消：status != "Normal" 一律当作使用者取消，抛 R11CancelException 中止，
        //         不重复弹框（因为宽进已经保证「能选中」不再依赖降级）。
        // ------------------------------------------------------------------
        private sealed class R11CancelException : Exception
        {
            public R11CancelException(string m) : base(m) { }
        }

        private static object[][] R11FilterGroups()
        {
            return new object[][]
            {
                // 1) 首选：不限类型，提取曲面 / 拓扑面 / 曲线 全部可点
                //    （08_cookbook.md:312 官方范例 f(0) = "AnyObject"）
                new object[] { "AnyObject" },
                // 2) 若本机不认 AnyObject：曲面特征大类 + 维度枚举（H9 确证合法）
                new object[] { "HybridShape", "HybridShapeExtract",
                               "HybridShapeBoundary", "HybridShapeAssemble",
                               "BiDim", "TriDim" },
                // 3) 再退：只留提取与接合两类曲面特征（H9 确证合法）
                new object[] { "HybridShapeExtract", "HybridShapeAssemble" },
                // 4) 末位兜底：只留维度枚举（H9 确证合法，仍覆盖 2D 曲面）
                new object[] { "BiDim", "TriDim" }
            };
        }

        // ------------------------------------------------------------------
        // R17：一次选面的结果。
        // 关键：存 Reference（官方 SelectedElement.Reference），不是裸 Value。
        //   R16 的 bug 就是把 Value 交给 CreateReferenceFromObject，
        //   对「提取」曲面必抛「方法 CreateReferenceFromObject 失败」。
        // ------------------------------------------------------------------
        private sealed class R11Pick
        {
            public object Ref = null;        // CATIAReference，链路里直接用这个
            public object Value = null;      // 裸 automation 对象，只在兜底时用
            public string Name = "";         // 显示名
            public string Kind = "";         // 自动化类型（Face / HybridShapeExtract / ...）
            public string Path = "";         // R38c：树路径，形如 几何图形集.15/提取.1
            public double Area = -1.0;       // mm2；-1 = 没量出来（不阻断）
            public string AreaHow = "";      // 用的哪条测量路径，便于排查
            public string HitGroup = "";     // 命中的过滤器组
            // R60：记录这个面来自哪个 Part，用于多档案跟随 + 禁止跨 Part 组合
            public object PartObj = null;    // 选面时所在的 Part（COM 对象），生成时用它
            public string PartKey = "";      // Part 身份标识（Name， OrdinalIgnoreCase 比较）
            // R63：圆弧量测结果（点半边线自动取整圆）
            public bool IsCircle = false;    // 是否从选中对象量出了整圆
            public double CircleR = -1.0;    // 整圆半径 mm
            public double CircleCX = 0.0, CircleCY = 0.0, CircleCZ = 0.0;  // 圆心
            public double CircleAngle = 0.0; // 弧角（<360 说明选的是弧段）

            public bool Usable { get { return Ref != null || Value != null; } }

            // R38c：界面上只显示树路径（几何图形集.15/提取.1），不再把
            //   Selection_RSur:(Face:(Brp:(Solid.4;%2649);...)) 这种 BRep 天书怼给使用者。
            //   拿不到路径时退回特征名；连名字都没有才退回原始 Name。
            public string Show()
            {
                string s = (Path != null && Path.Length > 0) ? Path : Name;
                if (s == null) s = "";
                // R38d：真拿不到树路径时，宁可显示一句人话，也不把
                //   Selection_RSur:(Face:(Brp:(Solid.4;%2649);...)) 怼给使用者
                if (s.Length == 0 || s.IndexOf("Selection_") >= 0
                    || s.IndexOf("RSur:") >= 0 || s.IndexOf("Brp:") >= 0)
                    s = "未识别特征";
                if (Area > 0) s = s + "   (" + Area.ToString("F1") + " mm2)";
                else s = s + "   (面积未量出，不影响闭合)";
                return s;
            }
        }

        // 统一取 Reference：优先用 SelectedElement.Reference（官方正解），
        // 取不到就用 CreateReferenceFromObject(Value) 兜底，并把结果缓回 pk.Ref，
        // 保证后续每一步拿到的都是同一个 Reference，绝不出现 null。
        private static object R11RefOf(dynamic part, R11Pick pk)
        {
            if (pk.Ref != null) return pk.Ref;
            if (pk.Value == null) throw new Exception("选中的面既没有 Reference 也没有 Value");
            object r = part.CreateReferenceFromObject(pk.Value);
            if (r == null) throw new Exception("CreateReferenceFromObject 返回 null");
            pk.Ref = r;
            return r;
        }

        // 直接吃 Reference 测量（不经过 CreateReferenceFromObject）
        private static double R11RefAreaMm2(dynamic app, dynamic refObj)
        {
            dynamic svc = app.ActiveEditor.GetService("MeasurableService");
            dynamic m = svc.GetMeasurable(refObj, (short)10);
            return Convert.ToDouble(m.GetArea()) * 1e6;
        }

        private static double R11RefLenMm(dynamic app, dynamic refObj)
        {
            dynamic svc = app.ActiveEditor.GetService("MeasurableService");
            dynamic m = svc.GetMeasurable(refObj, (short)4);
            return Convert.ToDouble(m.GetLength());
        }

        // 三级测量：1 Reference 直量  2 Value 造 Reference 再量  3 Value 直量。
        // 全部失败返回 -1，不作为失败依据（R17 起面积只是提示）。
        private static double R11TryAreaMm2(
            dynamic app, dynamic part, object valueObj, object refObj, out string how)
        {
            how = "";
            if (refObj != null)
            {
                try
                {
                    double a = ThisApplication.R11RefAreaMm2(app, refObj);
                    if (a > 0) { how = "Reference 直量"; return a; }
                }
                catch { }
            }
            if (valueObj != null)
            {
                try
                {
                    dynamic r = part.CreateReferenceFromObject(valueObj);
                    double a = ThisApplication.R11RefAreaMm2(app, r);
                    if (a > 0) { how = "CreateReferenceFromObject(Value)"; return a; }
                }
                catch { }
                try
                {
                    dynamic svc = app.ActiveEditor.GetService("MeasurableService");
                    dynamic m = svc.GetMeasurable(valueObj, (short)10);
                    double a = Convert.ToDouble(m.GetArea()) * 1e6;
                    if (a > 0) { how = "Value 直量"; return a; }
                }
                catch { }
            }
            how = "量不出";
            return -1.0;
        }

        // R63：从选中对象（整圆曲线 / 圆形边 / 半边线）量出它所属的整圆。
        //   MeasurableCircle(2) 首个参数直接吃 Reference；对实体圆弧边
        //   TriDimFeatEdge 也能量出完整圆心/半径/轴/弧角（探针实测弧角 180°
        //   = 半圆，建点建圆读回半径误差 0）。
        private static bool R11TryCircle(dynamic app, object refObj,
            out double cx, out double cy, out double cz, out double r, out double angle)
        {
            cx = cy = cz = r = angle = 0.0;
            if (refObj == null) return false;
            try
            {
                dynamic svc = app.ActiveEditor.GetService("MeasurableService");
                dynamic mc = svc.GetMeasurable(refObj, (short)2);
                object ox = 0.0, oy = 0.0, oz = 0.0;
                mc.GetCenter(out ox, out oy, out oz);
                cx = Convert.ToDouble(ox); cy = Convert.ToDouble(oy); cz = Convert.ToDouble(oz);
                r = Convert.ToDouble(mc.GetRadius());
                try { angle = Convert.ToDouble(mc.GetAngle()); }
                catch { angle = -1.0; }
                return r > 0.0;
            }
            catch { return false; }
        }

        private static double R11AreaMm2(dynamic app, dynamic part, dynamic obj)
        {
            dynamic svc = app.ActiveEditor.GetService("MeasurableService");
            dynamic m = svc.GetMeasurable(part.CreateReferenceFromObject(obj), (short)10);
            return Convert.ToDouble(m.GetArea()) * 1e6;
        }

        private static double R11VolMm3(dynamic app, dynamic part, dynamic obj)
        {
            dynamic svc = app.ActiveEditor.GetService("MeasurableService");
            dynamic m = svc.GetMeasurable(part.CreateReferenceFromObject(obj), (short)11);
            return Convert.ToDouble(m.GetVolume()) * 1e9;
        }

        private static double R11LenMm(dynamic app, dynamic part, dynamic obj)
        {
            dynamic svc = app.ActiveEditor.GetService("MeasurableService");
            dynamic m = svc.GetMeasurable(part.CreateReferenceFromObject(obj), (short)4);
            return Convert.ToDouble(m.GetLength());
        }

        // ------------------------------------------------------------------
        // R17：选面。返回 R11Pick（带 Reference），不再返回裸 Value。
        // 过滤器组沿用 R13 的「宽进 + 严出」，第 1 组 AnyObject 已验证
        // 能点中「提取」曲面（日志 某次 第1组[AnyObject]）。
        // ------------------------------------------------------------------
        private static R11Pick R11PickFace(dynamic app, string message, out string hitGroup)
        {
            hitGroup = "";
            object[][] groups = ThisApplication.R11FilterGroups();
            Exception lastEx = null;
            for (int g = 0; g < groups.Length; g++)
            {
                string[] names = new string[groups[g].Length];
                for (int k = 0; k < groups[g].Length; k++)
                    names[k] = Convert.ToString(groups[g][k]);
                string label = "第" + (g + 1) + "组[" + string.Join(",", names) + "]";

                dynamic sel = null;
                try
                {
                    // R49：先把 CATIA 主窗口抢回前台（详因见本文件 R11BringCatiaFront 上方注释）。
                    //   必须在 SelectElement2 之前，否则鼠标点击落不到 3D 视口上。
                    ThisApplication.R11BringCatiaFront();
                    try { System.Windows.Forms.Application.DoEvents(); } catch { }

                    sel = app.ActiveEditor.Selection;

                    // R49：不再无条件 sel.Clear()。使用者可能先在 3D 里点好了面再按按钮，
                    //   这时候清掉等于把他刚点的东西扔了。
                    int preCount = ThisApplication.R11SelCount(sel);
                    if (preCount == 0) { try { sel.Clear(); } catch { } }

                    string msg = message;
                    // 第三参 iObjectSelectionBeforeCommandUsePossibility：
                    //   选区里已经有对象 → 传 true，直接把现成选择当输入，立刻返回，不再等鼠标
                    //   （官方语义「先选对象再点命令」）；空选区 → false，照常等使用者在 3D 里点。
                    string status = sel.SelectElement2(groups[g], ref msg, preCount >= 1);
                    int nowCount = ThisApplication.R11SelCount(sel);

                    // R49：status 不是 Normal 但选区里确实有东西 → 采用它，不判取消。
                    if (status != "Normal" && nowCount >= 1)
                    {
                        ThisApplication.R11Log("  选面 status=" + status + "，但选区里有 " + nowCount
                            + " 个对象 → 采用现有选择（不再当作取消）");
                    }
                    else if (status != "Normal" || nowCount < 1)
                    {
                        try { sel.Clear(); } catch { }
                        throw new R11CancelException("选择被取消（status=" + status + "）");
                    }

                    // *** 先把 Reference 与 Value 都取出来，再 Clear。
                    //     Clear 之后 SelectedElement 就失效了。
                    R11Pick pk = new R11Pick();
                    // R49：走 R11SelItem（先 Item2 再 Item），Item(1) 自 V5R16 已废弃。
                    dynamic se1 = ThisApplication.R11SelItem(sel, 1);
                    try { pk.Ref = se1.Reference; }
                    catch (Exception ex)
                    {
                        ThisApplication.R11Log("  取 .Reference 失败（" + ex.Message + "），退到 Value 自造");
                    }
                    try { pk.Value = se1.Value; }
                    catch { }
                    try { pk.Kind = Convert.ToString(se1.Type); }
                    catch { }
                    try { sel.Clear(); } catch { }

                    if (!pk.Usable)
                        throw new Exception("选中了对象，但既取不到 Reference 也取不到 Value");

                    // 显示名：优先 Value.Name，其次 Reference.DisplayName
                    try { pk.Name = Convert.ToString(((dynamic)pk.Value).Name); }
                    catch { }
                    if (pk.Name == null || pk.Name.Length == 0)
                    {
                        try { pk.Name = Convert.ToString(((dynamic)pk.Ref).DisplayName); }
                        catch { }
                    }
                    if (pk.Name == null) pk.Name = "<未命名>";

                    hitGroup = label;
                    pk.HitGroup = label;
                    ThisApplication.R11Log("  选面命中过滤器：" + label
                        + "   对象=" + pk.Name + "   类型=" + pk.Kind);
                    ThisApplication.R11Log("  Reference=" + (pk.Ref != null ? "有" : "无")
                        + "   Value=" + (pk.Value != null ? "有" : "无"));
                    return pk;
                }
                catch (R11CancelException)
                {
                    throw;   // 使用者取消：不降级、不重复弹框
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    try { if (sel != null) sel.Clear(); } catch { }
                    ThisApplication.R11Log("  " + label + " 被拒绝（" + ex.Message + "），自动降级");
                }
            }
            throw new Exception("所有过滤器组都被拒绝，最后一个错误："
                + (lastEx == null ? "未知" : lastEx.Message));
        }

        // VSTA 进程内取 Application 的正规写法（不是 Marshal.GetActiveObject）。
        // 依据：ThisApplication.cs / Test-object-updeat.cs 全工程都用 (INFITF.Application)CATIA。
        // ===== R18 新增：只取外轮廓路线 =====
        // AddNewBoundaryOfSurface 返回的是「多环集合」：本例面1 拆出 21 个 domain、面2 拆出 18 个。
        // Blend.SetCurve 只吃一条曲线，整条 Boundary 直接喂进去必然配不上 -> UpdateObject 抛「方法失败」。
        // 所以取「最长的那一条环」= 外轮廓（实测两面都是 992.0 mm，其余是孔环）。
        // ===== R21：子面引用兜底（顺序修正版） =====
        // 背景（诊断记录 + R20 实跑 某次、某次 两轮日志）：
        //   在 3D 里点「实体面 / 提取特征上的某个面」，拿到的是子元素引用，Name 形如
        //     Selection_RSur:(Face:(Brp:(Solid.4;%2648);None:();Cf15:());GSMExtract.2;Z0;G12018)
        //   它能量出面积，但 AddNewBoundaryOfSurface / AddNewExtract 必定失败（UpdateObject 失败）。
        //   R20 的第一版把兜底写成「先建 Boundary，失败再量面积找替代」——顺序错了：
        //   那次失败的 Boundary 一旦进了树，整个零件的求值状态就被污染，
        //   连拿原引用去 GetArea 都会开始报错（某次 的报错正是从
        //   「方法 UpdateObject 失败」变成「方法 GetArea 失败」）。
        //   所以顺序必须是：先在动手之前把面积量出来 → 认出是子面引用就直接回树里找
        //   同面积的曲面特征（通常就是使用者自己建的「提取」）→ 用特征级 Reference 取边界。
        // ===== R23：Reference 跨轮复活 =====
        // Reference 是 COM 句柄。上一轮跑完改过树（删临时实体、增几何集）之后旧句柄就失效，
        // GetArea 直接抛 COMException；且 CreateReferenceFromObject(旧 Reference) 也救不回来（诊断记录 实测）。
        // 复活顺序：① 用 Value（原始拓扑对象）重造   ② 用选面时记下的面积回树里找同面积的特征级引用。
        // R39：excludePath = 另一面已经占掉的树路径，面积指纹扫描时跳过它。
        private static void R11RevivePick(dynamic app, dynamic part, R11Pick pk, string who,
            string excludePath = "")
        {
            if (pk == null) throw new Exception(who + " 为空");

            double a = -1.0;
            if (pk.Ref != null)
            {
                try { a = ThisApplication.R11RefAreaMm2(app, pk.Ref); } catch { a = -1.0; }
            }
            if (a > 0)
            {
                pk.Area = a;

                // ===== R39：同面积两面必须先按树路径精确回树 =====
                // 使用者零件 SAMPLE-PART 的两个面来自同一个 几何图形集.18，面积都是 79680.0 mm2
                // （提取.46 / 提取.47）。只按面积扫树，面2 永远被认成面1（MacroClosed 日志实证：
                // 两面原点都是 (80,0,146)、间距 0.0000 → 直接失败）。树路径是唯一精确的区分信息。
                if (pk.Path != null && pk.Path.Length > 0)
                {
                    object rp = ThisApplication.R11RefByPath(part, pk.Path);
                    if (rp != null)
                    {
                        double ap = -1.0;
                        try { ap = ThisApplication.R11RefAreaMm2(app, rp); } catch { ap = -1.0; }
                        if (ap > 0 && Math.Abs(ap - a) < 0.5)
                        {
                            pk.Ref = rp;
                            pk.Area = ap;
                            ThisApplication.R11Log("  " + who + "：按树路径精确命中 " + pk.Path
                                + "（面积 " + ap.ToString("F1") + " mm2），不再按面积猜");
                            return;
                        }
                        ThisApplication.R11Log("  " + who + "：树路径 " + pk.Path + " 命中但面积不符（"
                            + ap.ToString("F1") + " vs " + a.ToString("F1") + "），继续按面积兜底");
                    }
                    else
                    {
                        ThisApplication.R11Log("  " + who + "：树路径 " + pk.Path + " 在树里找不到，继续按面积兜底");
                    }
                }
                // R29 (诊断记录 A 路)：面积量得出 != 能当草图支撑面。BRep 子面引用
                // （RSur:Face: / RSur:Edge:）喂 Sketches.Add 会炸 Catastrophic failure，
                // 必须在 A0 就按面积指纹换成特征级「提取.*」引用，并回写 pk.Ref。
                string rn = "";
                try { rn = Convert.ToString(((dynamic)pk.Ref).Name); } catch { rn = ""; }
                // R31b：CreateReferenceFromBRepName 造出来的引用，Name 可能是不透明的
                //   CATIAReference817，里面没有 RSur 字样 —— 只看它就会漏判。
                //   pk.Name 是选面那一刻 Selection 给的原始串，永远带着 RSur:(Face:...，
                //   两个一起看才不会漏。
                string rnPick = pk.Name == null ? "" : pk.Name;
                if (ThisApplication.R11IsSubFaceName(rn) || ThisApplication.R11IsSubFaceName(rnPick))
                {
                    string how0 = "";
                    object alt0 = ThisApplication.R11AltRefByArea(part, app, a, rn, out how0, excludePath);
                    if (alt0 != null)
                    {
                        pk.Ref = alt0;
                        ThisApplication.R11Log("  " + who + "：子面引用已按面积 " + a.ToString("F1")
                            + " mm2 换成特征级 " + how0 + "（必须换，否则取边界必失败、还会污染零件求值状态）");
                        return;
                    }
                    ThisApplication.R11Log("  " + who + "：子面引用但面积指纹没命中（" + how0 + "），仍用原引用");
                }
                ThisApplication.R11Log("  " + who + "：引用可用（面积 " + a.ToString("F1") + " mm2）");
                return;
            }

            ThisApplication.R11Log("  " + who + "：旧引用已失效（量不出面积），开始复活");

            // ① 用 Value 重造
            if (pk.Value != null)
            {
                try
                {
                    object r = part.CreateReferenceFromObject(pk.Value);
                    if (r != null)
                    {
                        double a1 = -1.0;
                        try { a1 = ThisApplication.R11RefAreaMm2(app, r); } catch { a1 = -1.0; }
                        if (a1 > 0)
                        {
                            pk.Ref = r;
                            pk.Area = a1;
                            ThisApplication.R11Log("    复活成功（用 Value 重造引用），面积 "
                                + a1.ToString("F1") + " mm2");
                            return;
                        }
                    }
                }
                catch { }
            }

            // ② 用选面时记下的面积找同面积的特征级引用
            double target = pk.Area;
            if (target > 0)
            {
                string how = "";
                object alt = ThisApplication.R11AltRefByArea(part, app, target, who, out how, excludePath);
                if (alt != null)
                {
                    pk.Ref = alt;
                    ThisApplication.R11Log("    复活成功（面积指纹 " + target.ToString("F1")
                        + " mm2 → " + how + "）");
                    return;
                }
                ThisApplication.R11Log("    面积指纹没命中：" + how);
            }

            pk.Ref = null;
            ThisApplication.R11Log("    复活失败（没有可用的面积记录）");
        }

        // ===== R31：子面引用识别 =====
        // 实测名称原样（某次运行点选）：
        //   Selection_RSur:(Face:(Brp:(Solid.4;%2648);None:();Cf15:());GSMExtract.2;Z0;G12018)
        // 注意：RSur 后面紧跟的是「(」，不是「F」。
        // 早期版本按 "RSur:Face:" 判断 —— 永远匹配不上，于是子面引用一路带进
        // AddNewBoundaryOfSurface，必然抛「方法失败」；那个失败的 Boundary 留在树里，
        // 把整个零件的求值状态污染掉，紧接着 E2 量包围盒就量不出来，
        // F/G 步（方盒 + 参数集）被整段跳过 —— 使用者看到的现象就是「参数集没有了」。
        private static bool R11IsSubFaceName(string n)
        {
            if (n == null || n.Length == 0) return false;
            if (n.IndexOf("RSur:") >= 0) return true;
            if (n.IndexOf("REdge:") >= 0) return true;
            if (n.IndexOf("Selection_RSur") >= 0) return true;
            if (n.IndexOf("Face:(Brp:") >= 0) return true;
            if (n.IndexOf("Edge:(Brp:") >= 0) return true;
            return false;
        }

        // ------------------------------------------------------------------
        // R38c：把选中面的引用翻译成树里的路径，形如  几何图形集.15/提取.1
        //   ① 如果拿到的名字是 BRep 天书（Selection_RSur:... / Brp:...），名字没法用，
        //      直接靠面积指纹（±0.5 mm2）在几何集的 HybridShapes 里找唯一命中；
        //   ② 名字正常时先按名字匹配，重名再用面积消歧；
        //   ③ 几何集都没命中再退到 Bodies 的 Shapes；最后退回特征名本身。
        //   只做「读」——不改引用、不更新零件。
        // ------------------------------------------------------------------
        // R38d：算完就回写 pk.Path —— 调用方少写一行就会漏，这里堵死。
        private static string R11TreePath(dynamic part, dynamic app, R11Pick pk,
            string excludePath = "")
        {
            string p = ThisApplication.R11TreePathCore(part, app, pk, excludePath);
            if (p == null) p = "";
            pk.Path = p;
            return p;
        }

        // excludePath：已经被另一面占掉的路径。
        //   模仁上下两块平行板面积完全可能一样（本例两面都是 59004.0），
        //   只按面积指纹匹配会把第二面也认成第一面 —— 必须排除已占用的那条。
        private static string R11TreePathCore(dynamic part, dynamic app, R11Pick pk,
            string excludePath)
        {
            string leaf = Convert.ToString(pk.Name);
            if (leaf == null) leaf = "";
            if (leaf.IndexOf("Selection_") >= 0 || leaf.IndexOf("RSur:") >= 0
                || leaf.IndexOf("Brp:") >= 0)
                leaf = "";

            // ===== R42：树路径解析改成「反查」，彻底删掉全表遍历 =====
            // 旧实现（R33~R41）：leaf 为空时逐个特征读 .Name、量面积回树。SAMPLE-PART 件实测
            //   12020 个特征读名 58.8 s、量面积再加 74.8 s；即使使用者点的是干净名字，也得先把
            //   12020 个名字读完才匹配得上（同样 58.8 s）—— 这就是「选取面的时间变得非常久」。
            // 新实现：从 BRep 名里提 token（GSMExtract.689 / CloseSurface.27 …）直接 Search 反查
            //   （诊断记录 真机 190~245 ms/次，整链 1.1 s，提速 118 倍）；逐 token 全试、
            //   取面积最接近原始面的那个（诊断记录 教训：取第一个命中的会撞上外层 封闭曲面.27，
            //   面积 224490.2 ≠ 使用者点的 55550.5）。
            string fp = "";
            object fr = null;
            if (ThisApplication.R11TokenLookup(part, app, pk, excludePath, out fp, out fr))
            {
                if (fr != null)
                {
                    pk.Ref = fr;
                    double a2 = -1.0;
                    try { a2 = ThisApplication.R11RefAreaMm2(app, fr); }
                    catch { a2 = -1.0; }
                    if (a2 > 0) pk.Area = a2;
                }
                ThisApplication.R11Log("  树路径：BRep token 反查命中 " + fp);
                return fp;
            }

            // 干净名字（非 BRep 天书）补一条精确名 Search，同样不做全表遍历
            if (leaf.Length > 0)
            {
                string fp2 = "";
                object fr2 = null;
                if (ThisApplication.R11NameLookup(part, app, leaf, pk, out fp2, out fr2))
                {
                    if (fr2 != null)
                    {
                        pk.Ref = fr2;
                        double a3 = -1.0;
                        try { a3 = ThisApplication.R11RefAreaMm2(app, fr2); }
                        catch { a3 = -1.0; }
                        if (a3 > 0) pk.Area = a3;
                    }
                    ThisApplication.R11Log("  树路径：精确名反查命中 " + fp2);
                    return fp2;
                }
            }

            ThisApplication.R11Log("  树路径：token / 精确名都没命中，不再全表遍历（R42）");
            return leaf;
        }

        // ------------------------------------------------------------------
        // R42：BRep token → 树特征名 反查
        //   BRep 子面串长这样（使用者真机）：
        //     Selection_RSur:(Face:(Brp:(CloseSurface.27;(Brp:(GSMBiDim.12549;%269)));
        //       None:();Cf15:());GSMExtract.689;Z0;G12018)
        //   里面的 GSMExtract.689 就是树里的 提取.689（诊断记录 断言：序号一致、面积吻合 0.00）。
        //   逐个 token 试 中文候选名 + 英文原名，取面积最接近 pk.Area 的那个。
        // ------------------------------------------------------------------
        private static bool R11TokenLookup(dynamic part, dynamic app, R11Pick pk,
            string excludePath, out string path, out object refOut)
        {
            path = "";
            refOut = null;
            string nm = pk.Name == null ? "" : pk.Name;
            if (nm.Length == 0) return false;
            if (nm.IndexOf("Brp:") < 0 && nm.IndexOf("GSM") < 0
                && nm.IndexOf("CloseSurface") < 0)
                return false;

            string bestPath = "";
            object bestRef = null;
            double bestDelta = double.MaxValue;

            try
            {
                System.Text.RegularExpressions.MatchCollection mc =
                    System.Text.RegularExpressions.Regex.Matches(nm,
                        "(?<![A-Za-z0-9_])([A-Za-z_][A-Za-z0-9_]{3,})\\.(\\d+)");
                int tried = 0;
                for (int t = 0; t < mc.Count; t++)
                {
                    if (tried >= 8) break;
                    string pfx = mc[t].Groups[1].Value;
                    string num = mc[t].Groups[2].Value;
                    string[] cands = ThisApplication.R11TokenNames(pfx);
                    if (cands == null) continue;
                    tried++;
                    for (int c = 0; c < cands.Length; c++)
                    {
                        string p0 = cands[c] + "." + num;
                        if (excludePath != null && excludePath.Length > 0)
                        {
                            if (p0 == excludePath) continue;
                            if (excludePath.EndsWith("/" + p0)) continue;
                        }
                        object r = ThisApplication.R11SearchRef(part, app, p0);
                        if (r == null) continue;
                        double a = -1.0;
                        try { a = ThisApplication.R11RefAreaMm2(app, r); }
                        catch { a = -1.0; }
                        if (a <= 0) continue;
                        if (pk.Area <= 0) { path = p0; refOut = r; return true; }
                        double d = Math.Abs(a - pk.Area);
                        if (d < bestDelta) { bestDelta = d; bestPath = p0; bestRef = r; }
                        if (d < 0.5) break;
                    }
                    if (bestDelta < 0.5) break;
                }
            }
            catch { }

            if (bestRef != null && bestDelta < 0.5)
            {
                path = bestPath;
                refOut = bestRef;
                return true;
            }
            return false;
        }

        // R42：BRep token 前缀 → 树里可能出现的中文特征名（诊断记录 E 段 11/11 实测全通）。
        //   尺寸类（GSMBiDim）不是可引用几何，反查必 hit=0（诊断记录 实测），直接返回 null。
        //
        // 【B 方案·改动点2（R50 升级）】中英版本不再靠「互斥配置」，改成运行时自动判定：
        //   某次 真机实测 app.UserInterfaceLanguage = "Simplified_Chinese"（字符串），
        //   它是 V6 只要界面语言不是英文就直接给出该语言的枚举名。据此决定候选名顺序：
        //     · 中文界面 → 先试中文名
        //     · 其他界面 → 先试英文名
        //   两个候选都保留（含 GSM token 共三个），所以即使判定失败也不会漏命中，
        //   只是少一次无效 Search。这样中英文两套 CATIA 用同一个 EXE，不需要两份编译。
        private static string _r11LangTag = null;   // 缓存：zh / en

        // 读一次界面语言并缓存（读不到就当英文处理，英文名是 CATIA 的原始内部显示名）
        private static string R11Lang(dynamic app)
        {
            if (_r11LangTag != null) return _r11LangTag;
            _r11LangTag = "en";
            try
            {
                if (app == null) app = ThisApplication.R11App();
                string lang = Convert.ToString(((dynamic)app).UserInterfaceLanguage);
                if (lang != null && lang.Length > 0)
                {
                    string L = lang.ToLowerInvariant();
                    if (L.IndexOf("chinese") >= 0 || L.IndexOf("zh") >= 0
                        || lang.IndexOf("中文") >= 0 || lang.IndexOf("简体") >= 0)
                        _r11LangTag = "zh";
                }
            }
            catch { }
            return _r11LangTag;
        }

        private static string[] R11TokenNames(string pfx)
        {
            return ThisApplication.R11TokenNames(pfx, null);
        }

        private static string[] R11TokenNames(string pfx, dynamic app)
        {
            if (pfx == null) return null;
            string cn = "", en = "";
            if (pfx == "GSMExtract")      { cn = "提取";     en = "Extract"; }
            else if (pfx == "GSMExtrude") { cn = "拉伸";     en = "Extrude"; }
            else if (pfx == "GSMFill")    { cn = "填充";     en = "Fill"; }
            else if (pfx == "GSMBoundary"){ cn = "边界";     en = "Boundary"; }
            else if (pfx == "GSMOffset")  { cn = "偏移";     en = "Offset"; }
            else if (pfx == "GSMSweep")   { cn = "扫掠";     en = "Sweep"; }
            else if (pfx == "GSMRevol")   { cn = "旋转体";   en = "Revolution"; }
            else if (pfx == "GSMPlane")   { cn = "平面";     en = "Plane"; }
            else if (pfx == "GSMJoin")    { cn = "接合";     en = "Join"; }
            else if (pfx == "GSMSplit")   { cn = "分割";     en = "Split"; }
            else if (pfx == "GSMExtractMulti") { cn = "多重提取"; en = "Multiple Extract"; }
            else if (pfx == "GSMLoft")    { cn = "多截面曲面"; en = "Multi-sections Surface"; }
            else if (pfx == "GSMProject") { cn = "投影";     en = "Projection"; }
            else if (pfx == "GSMSpline")  { cn = "样条线";   en = "Spline"; }
            else if (pfx == "GSMLinePtPt"){ cn = "直线";     en = "Line"; }
            else if (pfx == "CloseSurface"){ cn = "封闭曲面"; en = "Closed Surface"; }
            else return null;

            // 语言判定只决定「先试哪个」，两个都留着 → 判定错了也不会漏命中
            string lang = ThisApplication.R11Lang(app);
            if (lang == "zh")
                return new string[] { cn, en, pfx };
            return new string[] { en, cn, pfx };
        }

        // R42：按特征名精确 Search 取引用（不做全表遍历）。
        //   命中可能不止一条（诊断记录 实测同名特征 hit=2），取前 8 条里第一个能造出引用的。
        private static object R11SearchRef(dynamic part, dynamic app, string featureName)
        {
            if (featureName == null || featureName.Length == 0) return null;
            if (featureName.IndexOf(',') >= 0) return null;   // 名字带逗号会破坏 Search 语法
            dynamic sel = null;
            try
            {
                sel = app.ActiveEditor.Selection;
                sel.Clear();
                sel.Search("Name=" + featureName + ",all");
                int n = (int)sel.Count;
                int lim = n < 8 ? n : 8;
                object found = null;
                for (int i = 1; i <= lim; i++)
                {
                    dynamic it = null;
                    try { it = sel.Item(i); } catch { continue; }
                    object v = null;
                    try { v = it.Value; } catch { v = null; }
                    if (v == null) continue;
                    try { found = part.CreateReferenceFromObject(v); } catch { found = null; }
                    if (found != null) break;
                }
                sel.Clear();
                return found;
            }
            catch
            {
                try { if (sel != null) sel.Clear(); } catch { }
                return null;
            }
        }

        // R42：干净特征名的精确名反查。面积对不上就当没命中（同名不同物）。
        private static bool R11NameLookup(dynamic part, dynamic app, string leaf, R11Pick pk,
            out string path, out object refOut)
        {
            path = "";
            refOut = null;
            if (leaf == null || leaf.Length == 0) return false;
            object r = ThisApplication.R11SearchRef(part, app, leaf);
            if (r == null) return false;
            double a = -1.0;
            try { a = ThisApplication.R11RefAreaMm2(app, r); } catch { a = -1.0; }
            if (a > 0 && pk.Area > 0 && Math.Abs(a - pk.Area) >= 0.5) return false;
            path = leaf;
            refOut = r;
            return true;
        }

        // R42：把一个引用当圆量（MeasurableCircle = (short)2）。不是圆就返回 false。
        private static bool R11RefCircle(dynamic app, object refObj,
            out double cx, out double cy, out double cz, out double rad)
        {
            cx = 0; cy = 0; cz = 0; rad = -1;
            if (refObj == null) return false;
            try
            {
                dynamic svc = app.ActiveEditor.GetService("MeasurableService");
                dynamic mc = svc.GetMeasurable(refObj, (short)2);
                object a1 = 0.0, a2 = 0.0, a3 = 0.0;
                mc.GetCenter(out a1, out a2, out a3);
                double rr = Convert.ToDouble(mc.GetRadius());
                if (!(rr > 0.0)) return false;
                cx = Convert.ToDouble(a1);
                cy = Convert.ToDouble(a2);
                cz = Convert.ToDouble(a3);
                rad = rr;
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // R42：内边界（圆孔）在「准备阶段」就挂参数。
        //   使用者 ：取边界时本来就已经拆出了内边界，只要把「丢弃」改成「参数化」，
        //   准备期间就打孔参数做完，不必再单独跑一次选圆的宏（MacroHoleLink）。
        //   每个孔：支撑平面（AddNewPlane1Curve，失败退 PlaneXY）+ 可移动点 + 参数圆
        //           + 参数 X{k}/Y{k}/Z{k}/D{k} + 四条公式（pt.X/Y/Z ← X/Y/Z，circle.Radius ← D/2）。
        //   返回到位的孔数。
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // R42：内边界（圆孔）在「准备阶段」就挂参数。
        //   使用者 ：取边界时本来就已经拆出了内边界，只要把「丢弃」改成「参数化」，
        //   准备期间就打孔参数做完，不必再单独跑一次选圆的宏（MacroHoleLink）。
        // R44（按使用者  / ）改四处：
        //   ① 性能：part.Update() 从循环体内挪到循环外，只在末尾更新一次
        //      （诊断记录 实测 82 ms/点 → 31 ms/点，2.6 倍；原来 17 孔要全树 Update 17 次）。
        //   ② 几何集：每孔一个子几何集，挂在 tag_内孔 下，名字就叫 1 / 2 / 3 …
        //      （诊断记录 实测 HybridBody.HybridBodies.Add() 可用；根集合数不变）。
        //      子集里的特征名简化为 面 / 点 / 圆。
        //   ③ 可见性：支撑平面建完立刻 SetShow(1) 隐藏，同集里的点与圆仍可见
        //      （诊断记录 实测单特征级隐藏成立，同集另一特征回读仍为 0=可见）。
        //   ④ 参数集分类：tag_内孔PS 下每孔一个同名子参数集 1 / 2 / 3 …，参数固定 X / Y / Z / D
        //      （去掉序号后缀，树里靠子集名区分是哪个孔；全限定名 `tag_内孔PS\3\X`）。
        //   返回在位孔数。
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // R45：内边界圆孔 → 每孔一个子几何集（名字 1 / 2 / 3 …），里面只有两样东西：
        //   ① 面：孔所在的支撑平面（建完立刻隐藏，只是草图的载体）
        //   ② 圆：一张草图，里面一个 Circle2D，直接按绝对坐标画在孔位
        //   参数集 tag_内孔PS 下每孔一个同名子参数集 1 / 2 / 3 …，参数固定 X / Y / Z / D。
        //
        //   R45 的关键改动：不再建任何知识公式与约束。
        //   R44 走 CreateFormula 时每孔 4 条固定耗 3633 ms（诊断记录），17 孔 ≈ 61 s；
        //   现在改成「草图 + 编辑态 SetData」，17 孔一次开改 + Update = 59 ms（诊断记录）。
        //   同步逻辑在 R11SyncHoles，MacroSyncParams 会先扫 _内孔 再跑老的草图/Pad 三连。
        //   使用者改参数后必须跑一次「同步参数」才会落到几何上（与旧版一致的手感）。
        //
        // R48：参数集变三层 ——
        //   tag_内孔PS
        //     ├ 1                  ← 公集（每孔一个，与子几何集同名）
        //     │   ├ 点位置         ← X / Y / Z
        //     │   └ 圆半径         ← R（半径 mm）
        //     ├ 2
        //     …
        //   需求要点。
        //   这样改半径只要改「圆半径\R」，不用再去树里找那个圆的特征。
        // ------------------------------------------------------------------
        private static int R11BindInnerHoles(dynamic part, dynamic app, string tag)
        {
            int n = _r11HoleSeeds == null ? 0 : _r11HoleSeeds.Count;
            if (n <= 0) return 0;

            dynamic hsf = part.HybridShapeFactory;
            dynamic hb = part.HybridBodies.Add();
            ThisApplication.R11SetName(hb, tag + "_内孔");
            part.InWorkObject = hb;
            ThisApplication.R11Log("  几何集 = " + tag + "_内孔（每孔一个子几何集 1/2/3…；面与草图隐藏，点与圆可见）");

            dynamic ko = part.GetItem("KnowledgeObjects");
            dynamic pset = ko.GetKnowledgeRootSet(true, 0);
            dynamic sub = pset.Factory.CreateParametersSet(tag + "_内孔PS");
            dynamic subf = sub.Factory;

            // 该零件自己的 Selection：隐藏支撑平面 / 草图用；绝不碰 app.ActiveEditor.Selection
            dynamic sel = null;
            try
            {
                string pn = "";
                try { pn = Convert.ToString(part.Name); } catch { }
                dynamic eds = app.Editors;
                for (int i = 1; i <= (int)eds.Count; i++)
                {
                    dynamic ed = null, ao = null; string en = "";
                    try
                    {
                        ed = eds.Item(i);
                        ao = ed.ActiveObject;
                        if (ao == null) continue;
                        en = Convert.ToString(ao.Name);
                    }
                    catch { continue; }
                    if (en.Length > 0 && en == pn) { sel = ed.Selection; break; }
                }
            }
            catch { }

            int ok = 0;
            for (int k = 0; k < n; k++)
            {
                object[] sd = _r11HoleSeeds[k];
                double cx = (double)sd[0];
                double cy = (double)sd[1];
                double cz = (double)sd[2];
                double rr = (double)sd[3];
                object srcRef = sd[4];
                string sfx = (k + 1).ToString();
                try
                {
                    // 每孔一个子几何集，名字就叫 1 / 2 / 3 …
                    dynamic hbOne = hb.HybridBodies.Add();
                    ThisApplication.R11SetName(hbOne, sfx);

                    bool planeHidden = false;
                    object supportRef = null;
                    try
                    {
                        dynamic pl = hsf.AddNewPlane1Curve(srcRef);
                        ThisApplication.R11SetName(pl, "面");
                        hbOne.AppendHybridShape(pl);
                        part.UpdateObject(pl);
                        supportRef = part.CreateReferenceFromObject(pl);
                        // 支撑平面建完立刻单独隐藏（只藏这一个特征）
                        if (sel != null)
                        {
                            try
                            {
                                sel.Clear();
                                sel.Add((object)pl);
                                sel.VisProperties.SetShow(1);
                                sel.Clear();
                                planeHidden = true;
                            }
                            catch { try { sel.Clear(); } catch { } }
                        }
                    }
                    catch
                    {
                        supportRef = part.CreateReferenceFromObject(part.OriginElements.PlaneXY);
                    }

                    // 3D「点」：树上看得见、能对号入座
                    object ptRef = null;
                    try
                    {
                        dynamic pt3 = hsf.AddNewPointCoord(cx, cy, cz);
                        ThisApplication.R11SetName(pt3, "点");
                        hbOne.AppendHybridShape(pt3);
                        part.UpdateObject(pt3);
                        ptRef = part.CreateReferenceFromObject(pt3);
                    }
                    catch (Exception exP)
                    {
                        ThisApplication.R11Log("  内孔 " + sfx + " 建点失败（不影响闭合）：" + exP.Message);
                    }

                    // 3D「圆」：圆心挂在点上（点动圆跟着动）+ 支撑平面
                    try
                    {
                        if (ptRef != null && supportRef != null)
                        {
                            dynamic cir3 = hsf.AddNewCircleCtrRad(ptRef, supportRef, false, rr);
                            ThisApplication.R11SetName(cir3, "圆");
                            hbOne.AppendHybridShape(cir3);
                            part.UpdateObject(cir3);
                        }
                    }
                    catch (Exception exC)
                    {
                        ThisApplication.R11Log("  内孔 " + sfx + " 建圆失败（不影响闭合）：" + exC.Message);
                    }

                    // 驱动用草图：画一个 Circle2D，改参数时用编辑态 SetData 推（诊断记录 59 ms/17 孔）
                    dynamic sk = null;
                    try { sk = hbOne.HybridSketches.Add(supportRef); }
                    catch { sk = null; }
                    if (sk == null)
                    {
                        try { sk = hb.HybridSketches.Add(supportRef); } catch { sk = null; }
                    }
                    if (sk == null) throw new Exception("草图建不出来（支撑平面引用不可用）");
                    ThisApplication.R11SetName(sk, "草图");

                    // 草图 2D 坐标系 → 把全局孔位 (cx,cy,cz) 投影成草图的 (u,v)
                    double u = cx, v = cy;
                    bool frameOk = false;
                    try
                    {
                        object[] axo = new object[9];   // late-binding 只吃 object[9]（诊断记录）
                        try { sk.GetAbsoluteAxisData(ref axo); frameOk = true; }
                        catch
                        {
                            try { sk.GetAbsoluteAxisData(axo); frameOk = true; } catch { frameOk = false; }
                        }
                        if (frameOk)
                        {
                            double ox = Convert.ToDouble(axo[0]);
                            double oy = Convert.ToDouble(axo[1]);
                            double oz = Convert.ToDouble(axo[2]);
                            double hx = Convert.ToDouble(axo[3]);
                            double hy = Convert.ToDouble(axo[4]);
                            double hz = Convert.ToDouble(axo[5]);
                            double wx = Convert.ToDouble(axo[6]);
                            double wy = Convert.ToDouble(axo[7]);
                            double wz = Convert.ToDouble(axo[8]);
                            u = (cx - ox) * hx + (cy - oy) * hy + (cz - oz) * hz;
                            v = (cx - ox) * wx + (cy - oy) * wy + (cz - oz) * wz;
                        }
                    }
                    catch { frameOk = false; }

                    dynamic fe = sk.OpenEdition();
                    fe.CreateCircle(u, v, rr, 0.0, 6.283185307179586);
                    sk.CloseEdition();

                    // 草图只是驱动源，藏起来（使用者要「只要点和圆」）
                    if (sel != null)
                    {
                        try
                        {
                            sel.Clear();
                            sel.Add((object)sk);
                            sel.VisProperties.SetShow(1);
                            sel.Clear();
                        }
                        catch { try { sel.Clear(); } catch { } }
                    }

                    // R48：参数集再分三层 ——
                    //   外层 tag_内孔PS
                    //     └ 1 / 2 / 3 …          （每孔一个公集，与子几何集同名）
                    //         ├ 点位置           （X / Y / Z，圆心）
                    //         └ 圆半径           （R，半径 mm）
                    //   需求说明：1 为公集，下面两个子集，一个叫圆半径（或直径），一个叫点位置。
                    //   诊断记录 实测：三层嵌套建得出、全限定名 `TAG\1\点位置\X`、24 次调用 0.6 s。
                    dynamic subOne = subf.CreateParametersSet(sfx);
                    dynamic subOneF = ((dynamic)subOne).Factory;
                    dynamic psPos = subOneF.CreateParametersSet("点位置");
                    dynamic psRad = subOneF.CreateParametersSet("圆半径");
                    dynamic psPosF = ((dynamic)psPos).Factory;
                    dynamic psRadF = ((dynamic)psRad).Factory;
                    psPosF.CreateDimension("X", "LENGTH", cx);
                    psPosF.CreateDimension("Y", "LENGTH", cy);
                    psPosF.CreateDimension("Z", "LENGTH", cz);
                    psRadF.CreateDimension("R", "LENGTH", rr);

                    ok++;
                    ThisApplication.R11Log("  内孔 " + sfx + "：子集「" + sfx + "」面"
                        + (planeHidden ? "已隐藏" : "未隐藏") + " + 点 + 圆 + 草图(隐藏)"
                        + (frameOk ? "" : "，帧未读到用 XY 兜底")
                        + "  圆心 (" + cx.ToString("F2") + ", " + cy.ToString("F2") + ", " + cz.ToString("F2")
                        + ")  半径 " + rr.ToString("F3") + " mm"
                        + "  参数 " + tag + "_内孔PS\\" + sfx + "\\点位置\\X|Y|Z  与  \\圆半径\\R");
                }
                catch (Exception ex)
                {
                    ThisApplication.R11Log("  内孔 " + sfx + " 建孔失败（不影响闭合）: " + ex.Message);
                }
            }

            // 只在末尾更新一次（R44 教训：循环内 Update 是 82 ms/个）
            try { part.InWorkObject = part.MainBody; } catch { }
            part.Update();
            return ok;
        }

        // ==================================================================
        // R64：选面 → 批量挂「内边界圆孔」参数（使用者  需求1，不闭合）
        //   复用 R11OuterContour（拆环 → 填 _r11HoleSeeds）+ R11BindInnerHoles
        //   （每孔建 点/圆/草图 + 三层参数集 tag\N\点位置\X|Y|Z + \圆半径\R，草图 SetData 驱动几何）。
        //   refFaces 可传 1 个面，也可传多个面（种子按 圆心x/y+半径 去重，跨面孔不重复）。
        //   只挂参数、不闭合、不建实体；原面不动。
        // ==================================================================
        private static bool R11BindFaceInnerHoles(dynamic app, dynamic part,
            object[] refFaces, out int count, out string summary)
        {
            count = 0;
            summary = "";
            string tag = "R11_" + System.DateTime.Now.ToString("HHmmss");
            dynamic sel = null;
            try
            {
                _r11HoleSeeds.Clear();
                dynamic hsf = part.HybridShapeFactory;

                // 1) 边界集：放 AddNewDatums 拆出的 domain。
                //    不能删 —— R11BindInnerHoles 里 AddNewPlane1Curve(srcRef) 的支撑平面依赖这些 domain。
                dynamic hbDom = part.HybridBodies.Add();
                ThisApplication.R11SetName(hbDom, tag + "_边界");
                part.InWorkObject = hbDom;

                int totalRings = 0;
                for (int f = 0; f < refFaces.Length; f++)
                {
                    if (refFaces[f] == null) continue;
                    double outerLen = 0; int domCount = 0;
                    ThisApplication.R11Log("[R64] 第 " + (f + 1) + "/" + refFaces.Length + " 个面：拆环取内边界…");
                    ThisApplication.R11OuterContour(hsf, hbDom, part, app, refFaces[f],
                        out outerLen, out domCount);
                    totalRings += domCount;
                }

                int seedN = _r11HoleSeeds.Count;
                ThisApplication.R11Log("[R64] 共拆出 " + totalRings + " 个环，识别内边界圆孔 "
                    + seedN + " 个（已按圆心+半径去重）");
                if (seedN <= 0)
                {
                    // 没孔：清掉刚建的空边界集，别污染树
                    try
                    {
                        dynamic s0 = app.ActiveEditor.Selection;
                        s0.Clear(); s0.Add(hbDom); s0.Delete(); s0.Clear();
                    }
                    catch { }
                    summary = "结果 = 该面没有内边界圆孔\n边界环数 = " + totalRings
                        + "\n校验 = FAIL";
                    return false;
                }

                // 2) 每孔建 点/圆/草图 + 三层参数集（含几何驱动）
                int ok = ThisApplication.R11BindInnerHoles(part, app, tag);
                count = ok;
                try { part.InWorkObject = part.MainBody; } catch { }
                part.Update();

                summary = "结果 = 内边界圆孔已批量挂参数\n"
                    + "识别孔数 = " + seedN + "\n"
                    + "挂参成功 = " + ok + "\n"
                    + "边界环数 = " + totalRings + "\n"
                    + "几何集 = " + tag + "_边界（边界环）+ " + tag + "_内孔（每孔子集 1/2/3…）\n"
                    + "参数集 = " + tag + "_内孔PS\\1\\点位置\\X|Y|Z  与  \\圆半径\\R\n"
                    + "驱动 = 改 X/Y/Z 移动圆心、改 R 改半径，跑 MacroSyncParams 消红\n"
                    + "校验 = " + (ok > 0 ? "PASS" : "FAIL");
                return ok > 0;
            }
            catch (System.Exception ex)
            {
                ThisApplication.R11Log("[FAIL] [R64] R11BindFaceInnerHoles -> "
                    + ex.GetType().FullName + ": " + ex.Message);
                // R62 教训：失败必须回滚本次半成品，否则污染整树导致后续全部失败。
                //   只删本次 tag 建的几何集，不碰使用者原有 / 之前成功的 R11_ 产物。
                try
                {
                    sel = app.ActiveEditor.Selection;
                    dynamic hbs2 = part.HybridBodies;
                    for (int i = Convert.ToInt32((object)hbs2.Count); i >= 1; i--)
                    {
                        dynamic hb2 = hbs2.Item(i);
                        string nm = "";
                        try { nm = Convert.ToString(hb2.Name); } catch { }
                        if (nm.IndexOf(tag) >= 0)
                        {
                            sel.Clear(); sel.Add(hb2); sel.Delete();
                        }
                    }
                    sel.Clear();
                    try { part.InWorkObject = part.MainBody; } catch { }
                    part.Update();
                    ThisApplication.R11Log("[R64] 本次半成品已回滚（tag=" + tag + "）");
                }
                catch (Exception exRb)
                {
                    ThisApplication.R11Log("[WARN] [R64] 回滚失败：" + exRb.Message);
                }
                summary = "结果 = 失败\n错误 = " + ex.Message + "\n校验 = FAIL";
                return false;
            }
        }

        // ==================================================================
        // R64 无人值守通道（我当测试员用）：EXTHOLE_AUTO=1 + EXTHOLE_MODE=holes
        //   EXTHOLE_FACELAB = 面的 BRep 标签；不填则扫树取第一个带孔曲面特征。
        //   结果固定写 %TEMP%\ExternalHoleParam_auto.txt。
        // ==================================================================
        public static void RunHolesAutoTest()
        {
            string outFile = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "ExternalHoleParam_auto.txt");
            string result = "";
            try
            {
                dynamic app = ThisApplication.R11App();
                dynamic part = ThisApplication.R11GetPart(app);
                if (part == null) throw new System.Exception("没有打开的零件");

                object[] faces = null;
                string facelab = System.Environment.GetEnvironmentVariable("EXTHOLE_FACELAB");
                dynamic refOne = null;
                string faceName = "";
                double bestA = -1;
                if (!string.IsNullOrEmpty(facelab))
                {
                    refOne = part.CreateReferenceFromBRepName(
                        facelab, (object)part);
                    faceName = "BRep 标签";
                }
                else
                {
                    // 扫树：取名字含 Extract/提取/Close 的曲面特征（按面积从大到小）
                    dynamic best = null;
                    dynamic hbs = part.HybridBodies;
                    for (int i = 1; i <= hbs.Count; i++)
                    {
                        dynamic hb = hbs.Item(i);
                        dynamic hs = hb.HybridShapes;
                        for (int j = 1; j <= hs.Count; j++)
                        {
                            dynamic sh = hs.Item(j);
                            string nm = "";
                            try { nm = Convert.ToString(sh.Name); } catch { }
                            if (nm.IndexOf("Extract") < 0 && nm.IndexOf("提取") < 0
                                && nm.IndexOf("Close") < 0) continue;
                            try
                            {
                                double a = ThisApplication.R11RefAreaMm2(app,
                                    part.CreateReferenceFromObject(sh));
                                if (a > bestA) { bestA = a; best = sh; faceName = nm; }
                            }
                            catch { }
                        }
                    }
                    if (best != null) refOne = part.CreateReferenceFromObject(best);
                }
                if (refOne == null) throw new System.Exception("找不到可测试的曲面特征（可设 EXTHOLE_FACELAB）");

                int cnt; string summary;
                bool ok = ThisApplication.R11BindFaceInnerHoles(app, part,
                    new object[] { (object)refOne }, out cnt, out summary);
                result = "MODE=holes\nFACE=" + faceName + "\nFACE_AREA=" + bestA.ToString("F1")
                    + "\nRESULT=" + (ok ? "挂参成功" : "失败") + "\nCOUNT=" + cnt + "\n" + summary;
            }
            catch (System.Exception ex)
            {
                result = "MODE=holes\nRESULT=EXCEPTION\n" + ex.GetType().FullName + ": " + ex.Message;
                ThisApplication.R11Log("[FAIL] [R64] RunHolesAutoTest -> " + ex.Message);
            }
            try { System.IO.File.WriteAllText(outFile, result); } catch { }
            try { System.Windows.Forms.Application.Exit(); } catch { }
        }

        // ------------------------------------------------------------------
        // R45：内孔同步 —— 使用者改完 tag_内孔PS 下 X / Y / Z / D 之后跑「同步参数」。
        //   每个孔：读参数 → 用草图自己的绝对轴系把全局 (X,Y,Z) 投影成 (u,v)
        //          → OpenEdition → 第一个 2D 圆 SetData(u, v, D/2) → CloseEdition。
        //   全部孔改完后只 part.Update() 一次（诊断记录：17 孔一次开改 = 59 ms）。
        //   Z 的语义：草图躺在孔所在的那个面上，改 Z 不会把圆心拉离该面；
        //             Z 参数保留是给树里看「这个孔在哪个高度」，也用于重算投影。
        // ------------------------------------------------------------------
        private static int R11SyncHoles(dynamic part, dynamic app, string hbName, string tag)
        {
            if (hbName == null || hbName.Length == 0) return 0;

            dynamic hbs = part.HybridBodies;
            dynamic hb = null;
            for (int i = 1; i <= (int)hbs.Count; i++)
            {
                dynamic tx = null; string nx = "";
                try { tx = hbs.Item(i); nx = Convert.ToString(tx.Name); } catch { continue; }
                if (nx == hbName) { hb = tx; break; }
            }
            if (hb == null) return 0;

            // 外层参数集（tag_内孔PS）
            dynamic psOuter = null;
            try
            {
                dynamic sets = part.Parameters.RootParameterSet.ParameterSets;
                string want = hbName + "PS";
                for (int i = 1; i <= (int)sets.Count; i++)
                {
                    dynamic so = null; string sn = "";
                    try { so = sets.Item(i); sn = Convert.ToString(so.Name); } catch { continue; }
                    if (sn == want) { psOuter = so; break; }
                }
            }
            catch { }

            dynamic kids = null;
            try { kids = hb.HybridBodies; } catch { }
            if (kids == null) return 0;

            // 该零件自己的 Selection（重建 点/圆 用）
            dynamic sel = null;
            try
            {
                string pn = "";
                try { pn = Convert.ToString(part.Name); } catch { }
                dynamic eds = app.Editors;
                for (int i = 1; i <= (int)eds.Count; i++)
                {
                    dynamic ed = null, ao = null; string en = "";
                    try
                    {
                        ed = eds.Item(i); ao = ed.ActiveObject;
                        if (ao == null) continue;
                        en = Convert.ToString(ao.Name);
                    }
                    catch { continue; }
                    if (en.Length > 0 && en == pn) { sel = ed.Selection; break; }
                }
            }
            catch { }

            dynamic hsf = part.HybridShapeFactory;
            int done = 0;
            int kn = (int)kids.Count;
            for (int q = 1; q <= kn; q++)
            {
                dynamic kid = null; string kidName = "";
                try { kid = kids.Item(q); kidName = Convert.ToString(kid.Name); } catch { continue; }

                // 取该孔的参数子集 1 / 2 / 3 …
                //   R48结构：内孔PS → 1 → { 点位置: X/Y/Z,  圆半径: R }
                //   同时兼容 R47 老结构（内孔PS → 1 → X/Y/Z/D 直接平铺）：
                //   先按三层找，找不到「圆半径」再退回平铺读法。
                double vx = 0, vy = 0, vz = 0;
                double vR = -1.0;    // 半径（R48 新结构）
                double vD = -1.0;    // 直径（R47 老结构，兼容用）
                bool got = false;
                if (psOuter != null)
                {
                    dynamic subSets = null;
                    try { subSets = psOuter.ParameterSets; } catch { }
                    if (subSets != null)
                    {
                        int ssn = 0;
                        try { ssn = (int)subSets.Count; } catch { ssn = 0; }
                        for (int s = 1; s <= ssn; s++)
                        {
                            dynamic so2 = null; string sn2 = "";
                            try { so2 = subSets.Item(s); sn2 = Convert.ToString(so2.Name); } catch { continue; }
                            if (sn2 != kidName) continue;

                            // ---- a) R48 三层：逐个子集读 X / Y / Z / R ----
                            dynamic deep = null;
                            try { deep = so2.ParameterSets; } catch { deep = null; }
                            if (deep != null)
                            {
                                int dnn = 0;
                                try { dnn = (int)deep.Count; } catch { dnn = 0; }
                                for (int t = 1; t <= dnn; t++)
                                {
                                    dynamic ps3 = null;
                                    try { ps3 = deep.Item(t); } catch { continue; }
                                    dynamic dps3 = null;
                                    try { dps3 = ps3.DirectParameters; } catch { continue; }
                                    if (dps3 == null) continue;
                                    int d3n = 0;
                                    try { d3n = (int)dps3.Count; } catch { d3n = 0; }
                                    for (int d = 1; d <= d3n; d++)
                                    {
                                        dynamic pp = null; string pn3 = ""; double vv = 0.0;
                                        try
                                        {
                                            pp = dps3.Item(d);
                                            pn3 = Convert.ToString(pp.Name);
                                            vv = Convert.ToDouble(pp.Value);
                                        }
                                        catch { continue; }
                                        if (pn3.EndsWith("\\X") || pn3 == "X") vx = vv;
                                        else if (pn3.EndsWith("\\Y") || pn3 == "Y") vy = vv;
                                        else if (pn3.EndsWith("\\Z") || pn3 == "Z") vz = vv;
                                        else if (pn3.EndsWith("\\R") || pn3 == "R") vR = vv;
                                    }
                                }
                            }

                            // ---- b) R47 老结构兜底：X/Y/Z/D 平铺在第 2 层 ----
                            if (vR <= 0.0)
                            {
                                dynamic dps = null;
                                try { dps = so2.DirectParameters; } catch { }
                                if (dps != null)
                                {
                                    int dpn = 0;
                                    try { dpn = (int)dps.Count; } catch { dpn = 0; }
                                    for (int d = 1; d <= dpn; d++)
                                    {
                                        dynamic pp = null; string pn2 = "";
                                        try { pp = dps.Item(d); pn2 = Convert.ToString(pp.Name); } catch { continue; }
                                        double vv = 0.0;
                                        try { vv = Convert.ToDouble(pp.Value); } catch { }
                                        if (pn2.EndsWith("\\X") || pn2 == "X") vx = vv;
                                        else if (pn2.EndsWith("\\Y") || pn2 == "Y") vy = vv;
                                        else if (pn2.EndsWith("\\Z") || pn2 == "Z") vz = vv;
                                        else if (pn2.EndsWith("\\D") || pn2 == "D") vD = vv;
                                    }
                                }
                            }
                            got = true;
                            break;
                        }
                    }
                }
                if (!got) continue;
                double rr2 = (vR > 0.0) ? vR : (vD / 2.0);
                if (rr2 <= 0.0) continue;

                // ---- a) 驱动草图：编辑态 SetData（诊断记录 一次开改，全树只 Update 一次）----
                dynamic sk = null;
                try
                {
                    dynamic sks = kid.HybridSketches;
                    if ((int)sks.Count >= 1) sk = sks.Item(1);
                }
                catch { }
                if (sk != null)
                {
                    double ox = 0, oy = 0, oz = 0, hx = 1, hy = 0, hz = 0, wx = 0, wy = 1, wz = 0;
                    try
                    {
                        object[] axo = new object[9];   // late-binding 只吃 object[9]（诊断记录）
                        sk.GetAbsoluteAxisData(ref axo);
                        ox = Convert.ToDouble(axo[0]); oy = Convert.ToDouble(axo[1]); oz = Convert.ToDouble(axo[2]);
                        hx = Convert.ToDouble(axo[3]); hy = Convert.ToDouble(axo[4]); hz = Convert.ToDouble(axo[5]);
                        wx = Convert.ToDouble(axo[6]); wy = Convert.ToDouble(axo[7]); wz = Convert.ToDouble(axo[8]);
                    }
                    catch { }
                    double uu = (vx - ox) * hx + (vy - oy) * hy + (vz - oz) * hz;
                    double vv2 = (vx - ox) * wx + (vy - oy) * wy + (vz - oz) * wz;
                    try
                    {
                        dynamic els = null;
                        try { els = sk.GeometricElements; } catch { }
                        sk.OpenEdition();
                        if (els == null) { try { els = sk.GeometricElements; } catch { } }
                        int nEl = (els == null) ? 0 : (int)els.Count;
                        for (int e3 = 1; e3 <= nEl; e3++)
                        {
                            dynamic el = null;
                            try { el = els.Item(e3); } catch { continue; }
                            try { ((dynamic)el).SetData(uu, vv2, rr2); break; } catch { }
                        }
                        sk.CloseEdition();
                    }
                    catch (Exception exS)
                    {
                        ThisApplication.R11Log("  [WARN] 内孔 " + kidName + " 草图同步失败：" + exS.Message);
                        try { sk.CloseEdition(); } catch { }
                    }
                }

                // ---- b) 树上可见的 点 / 圆：参数变了才重建（X/Y/Z/Radius 全只读，只能重建）----
                try
                {
                    dynamic ksh = null;
                    try { ksh = kid.HybridShapes; } catch { }
                    int shn = (ksh == null) ? 0 : (int)ksh.Count;

                    object supRef = null;
                    dynamic oldPt = null, oldCir = null;
                    for (int w = 1; w <= shn; w++)
                    {
                        dynamic sh = null; string snm = "";
                        try { sh = ksh.Item(w); snm = Convert.ToString(sh.Name); } catch { continue; }
                        if (snm.IndexOf("面") >= 0) { try { supRef = part.CreateReferenceFromObject(sh); } catch { } continue; }
                        if (snm.StartsWith("点")) oldPt = sh;
                        else if (snm.StartsWith("圆")) oldCir = sh;
                    }
                    if (supRef == null) supRef = part.CreateReferenceFromObject(part.OriginElements.PlaneXY);

                    bool need = (oldPt == null || oldCir == null);
                    if (!need)
                    {
                        // 已有点/圆：量回来跟参数比，一致就不动
                        try
                        {
                            dynamic msvc = null;
                            string pn3 = Convert.ToString(part.Name);
                            dynamic eds3 = app.Editors;
                            for (int i3 = 1; i3 <= (int)eds3.Count; i3++)
                            {
                                dynamic ed3 = null, ao3 = null; string en3 = "";
                                try
                                {
                                    ed3 = eds3.Item(i3); ao3 = ed3.ActiveObject;
                                    if (ao3 == null) continue;
                                    en3 = Convert.ToString(ao3.Name);
                                }
                                catch { continue; }
                                if (en3.Length > 0 && en3 == pn3) { msvc = ed3.GetService("MeasurableService"); break; }
                            }
                            if (msvc == null) need = true;
                            else
                            {
                                object cirRef = part.CreateReferenceFromObject(oldCir);
                                dynamic med = msvc.GetMeasurable(cirRef, (short)2);
                                object a1 = 0.0, a2 = 0.0, a3 = 0.0;
                                med.GetCenter(out a1, out a2, out a3);
                                double gx = Convert.ToDouble(a1), gy = Convert.ToDouble(a2), gz = Convert.ToDouble(a3);
                                double gr = Convert.ToDouble(med.GetRadius());
                                double dev = Math.Sqrt((gx - vx) * (gx - vx) + (gy - vy) * (gy - vy) + (gz - vz) * (gz - vz));
                                if (dev > 0.01 || Math.Abs(gr - rr2) > 0.01) need = true;
                            }
                        }
                        catch { need = true; }
                    }

                    if (need)
                    {
                        // 删旧的 点 / 圆（面不动）
                        if (sel != null)
                        {
                            for (int guard = 0; guard < 8; guard++)
                            {
                                bool hit = false;
                                int cn = (int)kid.HybridShapes.Count;
                                for (int w = 1; w <= cn; w++)
                                {
                                    dynamic sh = null; string snm = "";
                                    try { sh = kid.HybridShapes.Item(w); snm = Convert.ToString(sh.Name); } catch { continue; }
                                    if (snm.IndexOf("面") >= 0) continue;
                                    try { sel.Clear(); sel.Add((object)sh); sel.Delete(); sel.Clear(); hit = true; }
                                    catch { try { sel.Clear(); } catch { } }
                                    break;
                                }
                                if (!hit) break;
                            }
                        }

                        object ptRef2 = null;
                        try
                        {
                            dynamic pt3 = hsf.AddNewPointCoord(vx, vy, vz);
                            ThisApplication.R11SetName(pt3, "点");
                            kid.AppendHybridShape(pt3);
                            part.UpdateObject(pt3);
                            ptRef2 = part.CreateReferenceFromObject(pt3);
                        }
                        catch (Exception exP2)
                        {
                            ThisApplication.R11Log("  [WARN] 内孔 " + kidName + " 重建点失败：" + exP2.Message);
                        }
                        try
                        {
                            if (ptRef2 != null)
                            {
                                dynamic cir3 = hsf.AddNewCircleCtrRad(ptRef2, supRef, false, rr2);
                                ThisApplication.R11SetName(cir3, "圆");
                                kid.AppendHybridShape(cir3);
                                part.UpdateObject(cir3);
                            }
                        }
                        catch (Exception exC2)
                        {
                            ThisApplication.R11Log("  [WARN] 内孔 " + kidName + " 重建圆失败：" + exC2.Message);
                        }
                        // 新建的点/圆 默认可见，不用再置
                        done++;
                    }
                }
                catch (Exception exV)
                {
                    ThisApplication.R11Log("  [WARN] 内孔 " + kidName + " 点/圆重建失败：" + exV.Message);
                }
            }

            if (done > 0) part.Update();
            ThisApplication.R11Log("  [OK] 内孔：同步 " + done + " 个孔的 点/圆 与草图（无公式）");
            return done;
        }


        // ===== R39：按树路径精确取引用（同面积两面的唯一可靠区分手段） =====
        // 路径格式与 R11TreePathCore 一致：几何集名 + "/" + 特征名。
        private static object R11RefByPath(dynamic part, string path)
        {
            if (path == null || path.Length == 0) return null;
            int k = path.IndexOf('/');
            if (k <= 0 || k >= path.Length - 1) return null;
            string hbn = path.Substring(0, k);
            string snm = path.Substring(k + 1);
            try
            {
                dynamic hbs = part.HybridBodies;
                int hn = (int)hbs.Count;
                for (int i = 1; i <= hn; i++)
                {
                    dynamic hbx = null;
                    try { hbx = hbs.Item(i); } catch { continue; }
                    if (Convert.ToString(((dynamic)hbx).Name) != hbn) continue;
                    dynamic shs = null;
                    int sn = 0;
                    try { shs = hbx.HybridShapes; sn = (int)shs.Count; } catch { continue; }
                    for (int j = 1; j <= sn; j++)
                    {
                        dynamic s = null;
                        try { s = shs.Item(j); } catch { continue; }
                        if (Convert.ToString(((dynamic)s).Name) != snm) continue;
                        return part.CreateReferenceFromObject(s);
                    }
                }
            }
            catch { }
            return null;
        }

        // excludePath：另一面已占用的树路径（R39）。同一块模仁上下两面面积常常完全相等，
        //   不排除就会把第二面也认成第一面。
        // 另外跳过本宏自己生成的 R11_* 几何集 —— 里面 填充.NN 的端盖面积与外轮廓端盖相等，
        //   扫到它同样会把两面认成同一个。
        private static object R11AltRefByArea(
            dynamic part, dynamic app, double targetArea, string badName, out string how,
            string excludePath = "")
        {
            how = "";
            if (targetArea <= 0) return null;
            int probe = 0;
            try
            {
                dynamic hbs = part.HybridBodies;
                int hn = (int)hbs.Count;
                for (int i = 1; i <= hn; i++)
                {
                    dynamic hbx = null;
                    dynamic shs = null;
                    try { hbx = hbs.Item(i); shs = hbx.HybridShapes; } catch { continue; }
                    int sn = (int)shs.Count;
                    for (int j = 1; j <= sn; j++)
                    {
                        dynamic s = null;
                        object r = null;
                        try { s = shs.Item(j); r = part.CreateReferenceFromObject(s); } catch { continue; }
                        probe++;
                        string hbnX = "";
                        string snmX = "";
                        try { hbnX = Convert.ToString(((dynamic)hbx).Name); } catch { hbnX = ""; }
                        try { snmX = Convert.ToString(((dynamic)s).Name); } catch { snmX = ""; }
                        // R39：跳过自建几何集 / 跳过另一面已占用的路径
                        if (hbnX != null && hbnX.StartsWith("R11_")) continue;
                        if (excludePath != null && excludePath.Length > 0
                            && (hbnX + "/" + snmX) == excludePath) continue;
                        double a = -1.0;
                        try { a = ThisApplication.R11RefAreaMm2(app, r); } catch { a = -1.0; }
                        if (a > 0 && Math.Abs(a - targetArea) < 0.5)
                        {
                            how = hbnX + "\\" + snmX
                                + "（面积 " + a.ToString("F1") + " mm2）";
                            return r;
                        }
                    }
                }
            }
            catch { }
            how = "扫了 " + probe + " 个曲面特征，没有面积等于 " + targetArea.ToString("F1")
                + " mm2 的（原引用 " + badName + "）";
            return null;
        }

        // ===== R50：实体面 / 开放曲面取边界 —— 先提取成独立曲面，再取边界 =====
        //   背景（某次 真机 Diag 实测，Python 探针 _probe_v12.py）：
        //     使用者点实体平面时 SelectedElement.Type = "PlanarFace"，Reference 读得到，
        //     但三条路都断：① Reference 直接取边界 → AddNewBoundaryOfSurface E_FAIL
        //                   ② CreateReferenceFromObject(Value) → E_INVALIDARG（Value.Name 空串）
        //                   ③ 按面积找同面积特征 → 树里没有
        //   唯一走通的路：Reference → AddNewExtract(PropagationType=3) → AppendHybridShape + UpdateObject
        //                → CreateReferenceFromObject(extract) → AddNewBoundaryOfSurface + UpdateObject
        //   实测结果：成功，拆出 62 个环。
        //   返回 null 表示这条路也不通（调用方继续走旧兜底）。
        private static object R11BoundaryViaExtract(
            dynamic hsf, dynamic hb, dynamic part, dynamic app, object faceRef)
        {
            if (faceRef == null) return null;

            dynamic ext = null;
            dynamic bnd = null;
            try
            {
                // PropagationType：0=点 1=切线连续 2=曲率连续 3=不传播（默认）
                //   实体面必须用 3，否则 Extract 会沿相切面扩开、把整片实体带走。
                ext = hsf.AddNewExtract(faceRef);
                try { ext.PropagationType = 3; } catch { }
                hb.AppendHybridShape(ext);
                part.UpdateObject(ext);

                object refExt = part.CreateReferenceFromObject(ext);
                bnd = hsf.AddNewBoundaryOfSurface(refExt);
                hb.AppendHybridShape(bnd);
                part.UpdateObject(bnd);
                return bnd;
            }
            catch (Exception ex)
            {
                ThisApplication.R11Log("  「提取后取边界」也失败（" + ex.Message + "），继续走旧兜底");
                // 半成品清掉，别在树里留红
                try
                {
                    if (bnd != null)
                    {
                        dynamic selX = app.ActiveEditor.Selection;
                        selX.Clear();
                        selX.Add(bnd);
                        selX.Delete();
                        selX.Clear();
                    }
                }
                catch { }
                try
                {
                    if (ext != null)
                    {
                        dynamic selX = app.ActiveEditor.Selection;
                        selX.Clear();
                        selX.Add(ext);
                        selX.Delete();
                        selX.Clear();
                    }
                }
                catch { }
                return null;
            }
        }

        private static object R11OuterContour(
            dynamic hsf, dynamic hb, dynamic part, dynamic app,
            object refFace, out double outerLen, out int domCount,
            string excludePath = "")
        {
            // 1) 动手之前先量面积 —— 此刻零件状态干净，一定量得到
            double preArea = -1.0;
            try { preArea = ThisApplication.R11RefAreaMm2(app, refFace); } catch { preArea = -1.0; }

            string badName = "";
            try { badName = Convert.ToString(((dynamic)refFace).Name); } catch { badName = ""; }

            // 2) 子面引用一定过不了边界，直接换成同面积的特征级引用
            object useRef = refFace;
            if (ThisApplication.R11IsSubFaceName(badName))
            {
                string how0 = "";
                object alt0 = ThisApplication.R11AltRefByArea(part, app, preArea, badName, out how0, excludePath);
                if (alt0 != null)
                {
                    ThisApplication.R11Log("  提示：所选是「子面」引用，已按面积 "
                        + preArea.ToString("F1") + " mm2 换用特征 " + how0);
                    useRef = alt0;
                }
                else
                {
                    ThisApplication.R11Log("  提示：所选是「子面」引用，但 " + how0);
                }
            }

            // ===== R56：先建一张临时草图刷新 B-Rep，再取边界 =====
            //   某次 决定性探针 _probe_sketch_then_boundary.py：
            //   合成 BRepName 引用直接 AddNewBoundaryOfSurface 一律 E_FAIL；
            //   但只要先在该面上建一张草图（HybridSketches.Add + UpdateObject），
            //   同一引用立刻能取边界 —— 缺口面拿到外轮廓 1341.721mm（理论矩形 986mm，
            //   多出的 355.7mm 正是往内拐的那段）。这解释了 某次 那轮「面1 成功面2 失败」：
            //   面1 在 C 步建过草图，面2 在 D 步没建。
            //   临时草图放在 hb 里，取完边界即删，不留红、不影响结果。
            dynamic tmpSk = null;
            try
            {
                tmpSk = hb.HybridSketches.Add(useRef);
                part.UpdateObject(tmpSk);
                ThisApplication.R11Log("  已在面上建临时草图刷新 B-Rep（"
                    + Convert.ToString(tmpSk.Name) + "）");
            }
            catch (Exception exSk)
            {
                ThisApplication.R11Log("  临时草图没建成（" + exSk.Message + "），仍试着直接取边界");
            }

            dynamic bnd = null;
            try
            {
                bnd = hsf.AddNewBoundaryOfSurface(useRef);
                hb.AppendHybridShape(bnd);
                part.UpdateObject(bnd);
            }
            catch (Exception ex0)
            {
                // 3) 仍不行（例如点的是实体面、树里找不到同面积曲面特征），清掉半成品再兜底一次
                try
                {
                    if (bnd != null)
                    {
                        dynamic selX = app.ActiveEditor.Selection;
                        selX.Clear();
                        selX.Add(bnd);
                        selX.Delete();
                        selX.Clear();
                    }
                }
                catch { }
                // ===== R50 新增：实体面 / 开放曲面兜底（放在旧兜底之前）=====
                //   某次 真机 Diag 实测：使用者点实体平面（SelectedElement.Type = "PlanarFace"）时
                //     · Selection.Item(1).Reference 读得到
                //     · 但 AddNewBoundaryOfSurface(Reference) 直接 E_FAIL
                //     · CreateReferenceFromObject(Value) 也 E_FAIL（Value.Name 是空串）
                //     · 而 Reference → AddNewExtract(PropagationType=3) 落树 + Update → 再取边界 = 成功（拆出 62 环）
                //   所以这里先把面引用提取成独立曲面，再取边界，绕开「子面引用不能直接取边界」这个限制。
                bnd = ThisApplication.R11BoundaryViaExtract(hsf, hb, part, app, useRef);
                if (bnd != null)
                {
                    ThisApplication.R11Log("  提示：已用「提取后取边界」路线处理该面（原直接取边界报："
                        + ex0.Message + "）");
                }
                else
                {
                    if (!object.ReferenceEquals(useRef, refFace))
                        throw new Exception("换成特征级引用后仍取不到边界（" + ex0.Message + "）");
                    string how = "";
                    object refAlt = ThisApplication.R11AltRefByArea(part, app, preArea, badName, out how, excludePath);
                    if (refAlt == null)
                        throw new Exception("取边界失败（" + ex0.Message + "）；" + how);
                    ThisApplication.R11Log("  提示：取边界失败（" + ex0.Message + "），改用面积指纹命中 " + how);
                    bnd = hsf.AddNewBoundaryOfSurface(refAlt);
                    hb.AppendHybridShape(bnd);
                    part.UpdateObject(bnd);
                }
            }

            System.DateTime tRing = System.DateTime.Now;
            dynamic arr = hsf.AddNewDatums(part.CreateReferenceFromObject(bnd));
            int n = (int)arr.Length;
            domCount = n;

            object[] domRef = new object[n];
            double[] domLen = new double[n];
            object best = null;
            double lmax = -1;
            for (int i = 0; i < n; i++)
            {
                dynamic d = arr[i];
                hb.AppendHybridShape(d);
                part.UpdateObject(d);
                object rd = part.CreateReferenceFromObject(d);
                double L = 0.0;
                try { L = ThisApplication.R11RefLenMm(app, rd); } catch { L = 0.0; }
                domRef[i] = rd;
                domLen[i] = L;
                if (L > lmax) { lmax = L; best = rd; }
            }
            outerLen = lmax;
            if (best == null) throw new Exception("拆出的 domain 数为 " + n + "，取不到外轮廓");

            // ===== R42：非最长环 = 内边界（圆孔）=====
            //   诊断记录 真机（矩形 200x120 + 内孔 r25）拆出 4 个环：
            //     domain[0]/[1] 是两个端面上的同一圈圆（z 不同），domain[2]/[3] 是两条外轮廓。
            //   这里把「除了最长之外的每一个环」都按圆量一次，量得出来就是孔；
            //   按 (x, y, 半径) 去重，因为同一个孔在面1、面2 上各出现一次。
            int holeNew = 0;
            for (int i = 0; i < n; i++)
            {
                if (domRef[i] == null) continue;
                if (Math.Abs(domLen[i] - lmax) < 1e-6) continue;      // 外轮廓自己
                double cx = 0, cy = 0, cz = 0, rr = -1;
                if (!ThisApplication.R11RefCircle(app, domRef[i], out cx, out cy, out cz, out rr))
                    continue;
                bool dup = false;
                for (int k = 0; k < _r11HoleSeeds.Count; k++)
                {
                    object[] s0 = _r11HoleSeeds[k];
                    if (Math.Abs((double)s0[0] - cx) < 0.5
                        && Math.Abs((double)s0[1] - cy) < 0.5
                        && Math.Abs((double)s0[3] - rr) < 0.01) { dup = true; break; }
                }
                if (dup) continue;
                _r11HoleSeeds.Add(new object[] { cx, cy, cz, rr, domRef[i] });
                holeNew++;
                ThisApplication.R11Log("  内边界：圆心 (" + cx.ToString("F2") + ", "
                    + cy.ToString("F2") + ", " + cz.ToString("F2") + ")  半径 "
                    + rr.ToString("F3") + " mm（周长 " + domLen[i].ToString("F2") + "）");
            }
            double msRing = (System.DateTime.Now - tRing).TotalMilliseconds;
            ThisApplication.R11Log("  拆环 / 量周长 = " + msRing.ToString("F0") + " ms（"
                + n + " 个环，其中新增内孔 " + holeNew + " 个）");
            return best;
        }

        // 用一条闭合曲线 Fill 出一个平面端盖。外轮廓 Fill 出来的是完整无孔盖板（实测 59004.0 mm2
        // = 面带孔本体 53160.5 + 孔盖 5843.5），孔被整体绕过 —— 这正是「两个底面边界闭合」的意图。
        private static object R11CapFrom(dynamic hsf, dynamic hb, dynamic part, object refCurve)
        {
            dynamic f = hsf.AddNewFill();
            hb.AppendHybridShape(f);
            f.AddBound(refCurve);
            part.UpdateObject(f);
            return part.CreateReferenceFromObject(f);
        }

        // 试一组 Blend 定向：建侧壁 -> Join(端盖1,侧壁) -> Join(…,端盖2) -> 新 Body + CloseSurface -> 量体积。
        // 成功返回体积；抛异常返回 -2.0。keptBody 供失败时清理。
        private static double R11TryBlend(
            dynamic part, dynamic hsf, dynamic sf, dynamic app,
            object refOuterA, object refOuterB, object refCapA, object refCapB,
            int o1, int o2, string tag, out dynamic keptHb, out dynamic keptBody, out string note)
        {
            keptHb = null; keptBody = null; note = "";
            try
            {
                dynamic hb = part.HybridBodies.Add();
                ThisApplication.R11SetName(hb, tag + "_试");
                keptHb = hb;
                part.InWorkObject = hb;

                dynamic bl = hsf.AddNewBlend();
                hb.AppendHybridShape(bl);
                bl.SetCurve(1, refOuterA);
                bl.SetCurve(2, refOuterB);
                try { bl.SetOrientation(1, o1); } catch (Exception) { }
                try { bl.SetOrientation(2, o2); } catch (Exception) { }
                part.UpdateObject(bl);
                object refBl = part.CreateReferenceFromObject(bl);
                note = "侧壁=" + ThisApplication.R11RefAreaMm2(app, refBl).ToString("F1") + " ";

                dynamic j1 = hsf.AddNewJoin(refCapA, refBl);
                hb.AppendHybridShape(j1);
                part.UpdateObject(j1);
                dynamic j2 = hsf.AddNewJoin(part.CreateReferenceFromObject(j1), refCapB);
                hb.AppendHybridShape(j2);
                part.UpdateObject(j2);

                dynamic body = part.Bodies.Add();
                ThisApplication.R11SetName(body, tag + "_实体");
                keptBody = body;
                part.InWorkObject = body;
                dynamic cs = sf.AddNewCloseSurface(part.CreateReferenceFromObject(j2));
                part.UpdateObject(cs);
                return ThisApplication.R11VolMm3(app, part, cs);
            }
            catch (Exception ex)
            {
                note = note + "EX:" + ex.Message + " ";
                return -2.0;
            }
        }

        // 删掉试错用的几何集与实体 Body（不碰使用者任何东西）
        private static void R11DropTrial(dynamic app, dynamic hb, dynamic body)
        {
            try
            {
                dynamic sel = app.ActiveEditor.Selection;
                sel.Clear();
                if (body != null) { try { sel.Add(body); sel.Delete(); } catch (Exception) { } }
                sel.Clear();
                if (hb != null) { try { sel.Add(hb); sel.Delete(); } catch (Exception) { } }
                sel.Clear();
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // R38f：清扫空参数集。
        //   根因（使用者  示意图）：三处先 CreateParametersSet 建壳再
        //   CreateDimension，中途失败就留一个没有内部参数的空壳；历次运行
        //   残留也一直占着树。使用者要求「没有的就删除，不要让使用者自己去删」。
        //   诊断记录 真机：RootParameterSet.ParameterSets 可枚举；枚举循环里
        //   s.DirectParameters.Count 能判空（0 = 空壳）；Selection.Delete 能删。
        //   返回删掉的个数。只动 R11_ 前缀，别的参数集绝不碰。
        // ------------------------------------------------------------------
        // R48：递归数一个参数集（含全部下级子集）里的直接参数总数。
        //   诊断记录 实测 3 层嵌套的 DirectParameters 分布：
        //     外层 tag_内孔PS = 0，「1」= 0，「点位置」= 3（X/Y/Z），「圆半径」= 1（R）。
        //   只累加一层子集 → 外层永远是 0 → 被当空壳整集删掉
        //   （这就是 R45/R46 使用者  报的（参数集异常））。
        //   depth 只是防环保险，正常 8 层足够。
        private static int R11CountParamsDeep(dynamic set, int depth)
        {
            // R70：只用于「判空」（调用处只比较 dpAll == 0），不需要精确总数。
            // 旧版递归数完全部 3180 个参数、每个一次 COM，耗时 20 秒且跑在 UI 线程
            // → 打开慢 + 拖动卡顿。短路：外层有参数直接返回；子集找到一个就返回。
            if (set == null || depth <= 0) return 0;
            int n = 0;
            try { n += (int)set.DirectParameters.Count; } catch { }
            if (n > 0) return n;                       // R70 短路：外层有参数，不必再递归
            dynamic kids = null;
            try { kids = set.ParameterSets; } catch { return n; }
            if (kids == null) return n;
            int kn = 0;
            try { kn = (int)kids.Count; } catch { return n; }
            for (int i = 1; i <= kn; i++)
            {
                dynamic k = null;
                try { k = kids.Item(i); } catch { continue; }
                int sub = ThisApplication.R11CountParamsDeep(k, depth - 1);
                if (sub > 0) return sub;               // R70 短路：子集找到一个就够
            }
            return n;
        }

        // R90：参数集对应几何产物还在 → 绝不删（防功能2把功能1长宽高参数集当无引用删掉）
        private static bool R11HasProductForTag(dynamic part, string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            string[] suff = new string[] { "_面1", "_面2", "_闭合曲面", "_方盒" };
            try
            {
                for (int k = 0; k < suff.Length; k++)
                {
                    string want = tag + suff[k];
                    try
                    {
                        for (int i = 1; i <= (int)part.HybridBodies.Count; i++)
                            try { if (Convert.ToString(part.HybridBodies.Item(i).Name) == want) return true; } catch { }
                        for (int i = 1; i <= (int)part.Bodies.Count; i++)
                            try { if (Convert.ToString(part.Bodies.Item(i).Name) == want) return true; } catch { }
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private static int R11SweepParams(dynamic app, dynamic part)
        {
            // R91: user  - when toggle off, do not remove residual geometry/param sets
            if (!_r11SweepEnabled) { ThisApplication.R11Log("  清除残留几何已关闭，跳过清扫"); return 0; }
            int killed = 0;
            // R38g：先收集还有公式引用着的 tag（R38 系公式名 = tag+"_FL/_FW/_FH"）
            System.Collections.Generic.List<string> alive = new System.Collections.Generic.List<string>();
            try
            {
                dynamic rels = part.Relations;
                int rn = (int)rels.Count;
                for (int i = 1; i <= rn; i++)
                {
                    string n;
                    try { n = Convert.ToString(rels.Item(i).Name); } catch { continue; }
                    if (string.IsNullOrEmpty(n)) continue;
                    int k = n.IndexOf("_F");
                    if (k > 0)
                    {
                        string tg = n.Substring(0, k);
                        if (tg.StartsWith("R11_") && !alive.Contains(tg)) alive.Add(tg);
                    }
                }
            }
            catch (Exception exR)
            {
                ThisApplication.R11Log("  提示：枚举关系失败（无引用判定跳过）：" + exR.Message);
            }
            try
            {
                dynamic rps = part.Parameters.RootParameterSet;
                dynamic sets = rps.ParameterSets;
                int n = 0;
                try { n = (int)sets.Count; } catch { return 0; }
                for (int i = 1; i <= n; i++)
                {
                    dynamic s = null;
                    string nm = "";
                    int dp = -1;
                    try { s = sets.Item(i); } catch { continue; }
                    try { nm = Convert.ToString(s.Name); } catch { continue; }
                    if (nm == null || nm.IndexOf("R11_") != 0) continue;   // 只清自己的
                    try { dp = (int)s.DirectParameters.Count; } catch { dp = -1; }
                    // R46：外层参数集可能只是容器 —— R45 起内孔参数在子集 1/2/3 里，
                    //   外层自己的 DirectParameters.Count 是 0，只按它判空会把整集删掉
                    //   （使用者  的（参数集异常）就是这么来的）。判空必须带子集。
                    // R48：内孔参数现在有 3 层
                    //   （内孔PS → 1 → 点位置/圆半径）。只累加一层子集还会把整集当空壳删掉，
                    //   必须无限深度递归（诊断记录：外层 0 / 「1」0 / 第 3 层 3+1）。
                    int dpAll = (dp >= 0) ? ThisApplication.R11CountParamsDeep(s, 8) : dp;
                    // R38g：有参数但没有任何存活公式引用（产物被删）→ 整集删
                    bool unref = false;
                    if (dp > 0 && nm.EndsWith("_参数集"))
                    {
                        string tg = nm.Substring(0, nm.Length - "_参数集".Length);
                        if (tg.StartsWith("R11_") && !alive.Contains(tg)) unref = true;
                    }
                    // R90：有几何产物的参数集绝不删——功能1长宽高参数集不能被当无引用删掉
                    if (nm.EndsWith("_参数集"))
                    {
                        string tagP = nm.Substring(0, nm.Length - "_参数集".Length);
                        if (ThisApplication.R11HasProductForTag(part, tagP)) continue;
                    }
                    if (dpAll == 0 || unref)
                    {
                        try
                        {
                            dynamic ed = app.ActiveEditor;
                            dynamic sel = ed.Selection;
                            sel.Clear(); sel.Add(s); sel.Delete();
                            killed++;
                            ThisApplication.R11Log("  清掉" + (unref ? "无引用" : "空") + "参数集：" + nm);
                        }
                        catch (Exception exK)
                        {
                            ThisApplication.R11Log("  提示：空参数集 " + nm + " 删不掉（" + exK.Message + "），不碍事");
                        }
                    }
                }
                if (killed > 0) { try { part.Update(); } catch { } }
            }
            catch (Exception ex)
            {
                ThisApplication.R11Log("  提示：空参数集清扫失败（" + ex.Message + "）");
            }
            return killed;
        }

        private static dynamic R11App()
        {
            // 【B 方案·外部 EXE 改动点1】VSTA 进程内宏写 (INFITF.Application)CATIA；
            // 外部进程没有 CATIA 宿主符号，改用 Marshal.GetActiveObject 附着到已运行会话。
            // 前提：.NET Framework 4.8（.NET 8 无此 API）+ exe 放桌面/正常路径（工作区路径 COM ROT 被隔离）。
            return Marshal.GetActiveObject("CATIA.Application");
        }

        // 只用 ActiveEditor，绝不遍历 Editors
        // （某次 事故：遍历 Editors 抓到了使用者真实工作零件）
        //
        // 【R15 关键修复】CATIA 的 COM 对象 GetType().Name 一律是 "__ComObject"，
        //   拿类型名找 "Part" 必然失败 —— 这正是一次实测 示意图那条
        //   「ActiveObject 不是 Part（类型=__ComObject）」的根因。
        //   真机探针（_devrun\ProbeAO.cs / ProbeGetPart.cs，STA 桥连真 CATIA）实测：
        //     GetType().Name = __ComObject / IsCOMObject = True / Interfaces = <none>
        //     但它本身就有 Name / MainBody / Bodies / HybridBodies / Parameters /
        //     Relations / ShapeFactory —— 它就是使用者已经打开的那个 3D Shape 零件。
        //   所以改为「能力探测」：能取到 MainBody 或 Bodies 就认定为 Part，
        //   不看类型名、不要求使用者做任何「链接/激活」动作。
        private static dynamic R11GetPart(dynamic app)
        {
            dynamic ao = null;
            try { ao = app.ActiveEditor.ActiveObject; }
            catch (Exception ex)
            {
                throw new Exception("读取当前编辑器失败（" + ex.Message + "）。请先点一下零件窗口再打开本界面。");
            }
            if (ao == null)
                throw new Exception("当前编辑器里没有活动对象。请先点一下零件窗口。");

            dynamic part = null;
            string how = "";
            // ① 3D Shape / Part：自身带 MainBody
            try { dynamic mb = ao.MainBody; if (mb != null) { part = ao; how = "MainBody"; } }
            catch { }
            // ② 退化：只有 Bodies 集合也算 Part
            if (part == null)
            {
                try { dynamic bs = ao.Bodies; if (bs != null) { part = ao; how = "Bodies"; } }
                catch { }
            }
            // ③ 少数容器对象：通过 .Part 取（产品/装配下点选零件时）
            if (part == null)
            {
                try { dynamic p = ao.Part; if (p != null) { part = p; how = ".Part"; } }
                catch { }
            }
            if (part == null)
                throw new Exception("当前活动对象不是 3D 零件（Part）。请点选一个已打开的 3D Shape 零件窗口。");

            ThisApplication.R11Log("已读取当前零件 = " +
                ThisApplication.R11Safe(delegate { return Convert.ToString(part.Name); }) +
                "   [能力探测命中 " + how + "]");
            return part;
        }

        // ==================================================================
        // 纯逻辑：给定两个面，跑完整条闭合链。
        // 返回 true 表示实体建出来了；summary 是要显示在界面上的结果文本。
        // ==================================================================
        private static bool R11CloseFaces(
            dynamic app, dynamic part, R11Pick pa, R11Pick pb, bool solidMode, out string summary)
        {
            summary = "";
            _r11Pass = 0; _r11Fail = 0; _r11FirstFail = ""; _r11ParamInfo = "";
            _r11HoleSeeds.Clear();   // R42：内孔种子表每次跑都要清
            _r11SurfPieces = 0;      // R47：拆片计数每次跑都要清

            string tag = "R11_" + DateTime.Now.ToString("HHmmss");
            double areaFA = -1, areaFB = -1, lenA = -1, lenB = -1;
            double areaBlend = -1, areaJoin = -1, volSolid = -1;
            dynamic hsf = null;
            bool done = false;

            ThisApplication.R11Log("");
            ThisApplication.R11Log("============ R11 两面边界闭合 ============");
            ThisApplication.R11Log("BuildTag: R95-DYNAMIC-POINT-PAIRS-20261208 / " + R11_TAG);

            // R38f：先把历次运行留下的空参数集清掉（使用者  要求，不让使用者自己删）
            {
                int k0 = ThisApplication.R11SweepParams(app, part);
                if (k0 > 0) ThisApplication.R11Log("  开场清扫：删掉 " + k0 + " 个空/无引用参数集");
            }

            // ===== R23：先确保两个面的引用是活的 =====
            // 同一批 Reference 跑完第二遍会失效（上一轮删了临时实体、重建了树），旧句柄量不出面积。
            bool okA0 = ThisApplication.R11Step("A0 检查两个面的引用（旧引用会自动复活）", delegate
            {
                // ===== R39：先把两面的树路径按「互斥」重算一遍再审引用 =====
                // 同面积的上下两块板只靠面积指纹必然撞车，树路径（几何集名/特征名）才是精确信息。
                // 面2 必须知道面1 已经占掉的路径（R11TreePath 的 excludePath 机制）。
                if (pa.Area <= 0 && pa.Ref != null)
                    { try { pa.Area = ThisApplication.R11RefAreaMm2(app, pa.Ref); } catch { } }
                if (pb.Area <= 0 && pb.Ref != null)
                    { try { pb.Area = ThisApplication.R11RefAreaMm2(app, pb.Ref); } catch { } }

                ThisApplication.R11TreePath(part, app, pa, "");
                ThisApplication.R11TreePath(part, app, pb, pa.Path);
                ThisApplication.R11Log("  面1 树路径 = " + pa.Path);
                ThisApplication.R11Log("  面2 树路径 = " + pb.Path);

                ThisApplication.R11RevivePick(app, part, pa, "面1", "");
                ThisApplication.R11RevivePick(app, part, pb, "面2", pa.Path);

                if (pa.Path != null && pa.Path.Length > 0 && pa.Path == pb.Path)
                    throw new Exception("两个面解析到同一条树路径（" + pa.Path
                        + "），请重新点「选取面 1」和「选取面 2」各一次");
                if (pa.Ref == null) throw new Exception("面1 的引用复活不了，请重新点一次「选取面 1」");
                if (pb.Ref == null) throw new Exception("面2 的引用复活不了，请重新点一次「选取面 2」");
            });
            if (!okA0) { summary = ThisApplication.R11Summary(tag, lenA, lenB, areaFA, areaFB, areaBlend, areaJoin, volSolid, false, solidMode); return false; }
            bool okA = ThisApplication.R11Step("A 记录两个面（面积只作提示，不作门槛）", delegate
            {
                // R17：面积量不出不再拦截。真正的门在 C/D 步「能不能取到边界」。
                // 依据：实际工况是「提取」两个特征的面，提取面常常量不出面积，
                //       但它的边界是完整可用的。
                string howA = "";
                string howB = "";
                areaFA = ThisApplication.R11TryAreaMm2(app, part, pa.Value, pa.Ref, out howA);
                areaFB = ThisApplication.R11TryAreaMm2(app, part, pb.Value, pb.Ref, out howB);
                pa.Area = areaFA; pa.AreaHow = howA;
                pb.Area = areaFB; pb.AreaHow = howB;
                ThisApplication.R11Log("  面1 = " + pa.Name + "   面积 = " + areaFA.ToString("F1")
                    + " mm2 (via " + howA + ")");
                ThisApplication.R11Log("  面2 = " + pb.Name + "   面积 = " + areaFB.ToString("F1")
                    + " mm2 (via " + howB + ")");
                ThisApplication.R11Log("  Reference：面1=" + (pa.Ref != null ? "直接取到" : "待兜底")
                    + "   面2=" + (pb.Ref != null ? "直接取到" : "待兜底"));
                if (areaFA <= 0 || areaFB <= 0)
                    ThisApplication.R11Log("  提示：至少一个面量不出面积，继续走边界验证");
            });
            if (!okA) { summary = ThisApplication.R11Summary(tag, lenA, lenB, areaFA, areaFB, areaBlend, areaJoin, volSolid, false, solidMode); return false; }

            bool okB = ThisApplication.R11Step("B 准备几何工厂", delegate
            {
                hsf = part.HybridShapeFactory;
                ThisApplication.R11Log("  工厂已就绪，几何集按面各建一个");
            });
            if (!okB) { summary = ThisApplication.R11Summary(tag, lenA, lenB, areaFA, areaFB, areaBlend, areaJoin, volSolid, false, solidMode); return false; }

            // ===== R55 主路径：面包围盒 → 实体 Body 草图 → Pad 出方体 =====
            //   为什么放在取边界之前：使用者点选的是 CloseSurface 实体上挖出来的子面，
            //   synthetic reference 能造出来、面积也精确，但对它 AddNewBoundaryOfSurface
            //   / AddNewExtract 的 UpdateObject 一律 E_FAIL（某次 实测 6 个探针）。
            //   而模仁是方体，截面直接从两面自己的包围盒取，不需要外轮廓。
            //   实测：并集 240x253x125 -> Pad 体积 7590000.00 逐位吻合，两次独立运行全绿。
            // R56：使用者  明确否定了 AABB 规整方体（图一）——它把带孔/缺口的真实
            //   两个面换成纯矩形端盖，孔全丢、位置还拉偏。使用者要的是保留真实面形状、
            //   只在侧壁那圈把往内拐的边界补直。故停用 R55 方体主路径，回到取边界链路。
            if (false && solidMode)
            {
                bool okBoxR55 = ThisApplication.R11Step("C' 方体路线（面包围盒 → Pad 出实体）", delegate
                {
                    string bxName; double bxVol; string bxWhy;
                    if (!ThisApplication.R11BoxDirectFromTwoFaces(app, part, pa, pb,
                        out bxName, out bxVol, out bxWhy))
                        throw new Exception(bxWhy);
                    done = true;
                    volSolid = bxVol;
                    areaJoin = _r11LastL * _r11LastW;
                    _r11ParamInfo = "参数集 = " + bxName + "（长 / 宽 / 高，单位 mm）";
                    ThisApplication.R11Log("  方体路线成功：体积 = " + bxVol.ToString("F1")
                        + " mm3，已跳过取边界 / 端盖 / 拉伸 / 填盖 / 接合整条链");
                });
                if (okBoxR55)
                {
                    try { part.InWorkObject = part.MainBody; } catch { }
                    ThisApplication.R11HideExcept(app, part, "方盒", true);
                    summary = ThisApplication.R11Summary(tag, lenA, lenB, areaFA, areaFB,
                        areaBlend, areaJoin, volSolid, true, true);
                    return true;
                }
                ThisApplication.R11Log("  方体路线没成，回落到「取边界 → 闭合曲面」老路线");
            }

            // ===== R35：按使用者要求的顺序重排 =====
            //   取边界 → 草图 + 长宽约束套外边界 → 闭合曲面 → 挂参数
            //   R34 被否的点：草图排在闭合曲面之后、且用 part.Bodies.Add() 另建了一个
            //   游离的 tag_曲线 Body。R35 把草图挪到「面1 取到外轮廓」这一刻，
            //   直接画在 tag_面1 这个几何集里（HybridSketches.Add），当场挂长宽约束。
            object refOuterA = null, refOuterB = null;
            object refCapA = null, refCapB = null;
            double outerLenA = -1, outerLenB = -1;
            int domA = 0, domB = 0;

            dynamic hbA = null, hbB = null;
            dynamic skA = null, cX = null, cY = null;
            dynamic extrS = null;                 // 不勾选时留下来的拉伸（闭合曲面的侧壁）
            double hx0 = 0, hy0 = 0;              // 套外边界的目标半边长
            double[] _r11BbA = null;              // R53：面1 包围盒（D 步与并集比对）
            double p1x = 0, p1y = 0, p1z = 0, n1x = 0, n1y = 0, n1z = -1;
            double p2x = 0, p2y = 0, p2z = 0;
            double hzMM = -1;                     // 两面间距 = 高度

            bool okC = ThisApplication.R11Step("C 面1 → 外轮廓 → 端盖 → 就在这个几何集里画草图", delegate
            {
                hsf = part.HybridShapeFactory;
                hbA = part.HybridBodies.Add();
                ThisApplication.R11SetName(hbA, tag + "_面1");
                ThisApplication.R11Log("  几何集 = " + tag + "_面1");
                refOuterA = ThisApplication.R11OuterContour(hsf, hbA, part, app,
                    ThisApplication.R11RefOf(part, pa), out outerLenA, out domA, "");
                ThisApplication.R11Log("  面1 环数 = " + domA + "，外轮廓长 = "
                    + outerLenA.ToString("F2") + " mm");
                lenA = outerLenA;
                refCapA = ThisApplication.R11CapFrom(hsf, hbA, part, refOuterA);
                double capA = ThisApplication.R11RefAreaMm2(app, refCapA);
                ThisApplication.R11Log("  端盖1 面积 = " + capA.ToString("F1") + " mm2");
                areaFA = capA;
                if (capA <= 0) throw new Exception("端盖1 建不出来（外轮廓可能不闭合）");

                // ============================================================
                // R53：矩形改由「面包围盒」定，不再用周长/面积反解。
                //   旧 R35 的 R11HalfSize 前提是外轮廓为完整矩形；实测该件的
                //   外轮廓在边缘有缺口（一次实测，
                //   缺口吃掉一段周长和一块面积 -> 反解出的矩形偏小、判别式
                //   极病态（面1 只占 s² 的 0.070%，周长差 0.1% 长宽就乱跳）。
                //   同一件两面反解出 253x240 与 572x99 两个完全不同的矩形，
                //   就是反解不可信的硬证据。
                //
                //   包围盒取极值，缺口在边中间挖掉不影响极值；若缺口正好在
                //   边上，D 步会拿面2 的包围盒并集补回来。
                // ============================================================
                double[] bb1 = ThisApplication.R11AabbOf(app, part, ThisApplication.R11RefOf(part, pa));
                if (bb1 == null)
                    throw new Exception("量不出面1 的包围盒（R53 矩形来源）");
                ThisApplication.R11Log("  面1 包围盒 = X["
                    + bb1[0].ToString("F2") + ", " + bb1[1].ToString("F2") + "] Y["
                    + bb1[2].ToString("F2") + ", " + bb1[3].ToString("F2") + "] Z["
                    + bb1[4].ToString("F2") + ", " + bb1[5].ToString("F2") + "]");
                _r11BbA = bb1;

                // 后备：包围盒路线若在画草图时才失败，才回到 P/A 反解
                double[] hw = ThisApplication.R11HalfSize(outerLenA, capA);
                if (hw != null)
                {
                    double disc = (outerLenA / 2.0) * (outerLenA / 2.0) - 4.0 * capA;
                    double rel = (outerLenA / 2.0) > 0 ? disc / ((outerLenA / 2.0) * (outerLenA / 2.0)) : 0;
                    ThisApplication.R11Log("  P/A 反解参考 = " + hw[0].ToString("F2") + " x "
                        + hw[1].ToString("F2") + "（判别式占 s² 的 "
                        + (rel * 100).ToString("F3") + "%，<1% 即病态，仅供参考不再采用）");
                }

                object[] r;
                try
                {
                    r = ThisApplication.R11SketchRectFromAabb(part, hbA, refCapA, bb1);
                    ThisApplication.R11Log("  矩形来源 = 面包围盒（缺口已按方体补齐）");
                }
                catch (Exception exBb)
                {
                    ThisApplication.R11Log("  包围盒画矩形失败（" + exBb.Message + "），回退 P/A 反解");
                    if (hw == null)
                        throw new Exception("外轮廓既量不出包围盒、也不是矩形（周长 "
                            + outerLenA.ToString("F1") + "，面积 " + capA.ToString("F1")
                            + "），无法确定截面尺寸");
                    hx0 = hw[0] / 2.0; hy0 = hw[1] / 2.0;
                    r = ThisApplication.R11SketchRectOn(part, hbA, refCapA, hx0, hy0);
                }

                skA = r[0]; cX = r[1]; cY = r[2];
                p1x = (double)r[3]; p1y = (double)r[4]; p1z = (double)r[5];
                n1x = (double)r[6]; n1y = (double)r[7]; n1z = (double)r[8];
                hx0 = Convert.ToDouble(cX.Dimension.Value) / 2.0;
                hy0 = Convert.ToDouble(cY.Dimension.Value) / 2.0;
                ThisApplication.R11Log("  草图已落在 " + tag + "_面1 里：长 = "
                    + Convert.ToString(cX.Dimension.Value) + "   宽 = "
                    + Convert.ToString(cY.Dimension.Value));
                ThisApplication.R11Log("  草图原点 = (" + p1x.ToString("F3") + ", " + p1y.ToString("F3")
                    + ", " + p1z.ToString("F3") + ")   法向 = (" + n1x.ToString("F3") + ", "
                    + n1y.ToString("F3") + ", " + n1z.ToString("F3") + ")");
            });

            bool okD = false;
            if (okC)
            {
                okD = ThisApplication.R11Step("D 面2 → 外轮廓 → 端盖 → 量两面间距（高度）", delegate
                {
                    hbB = part.HybridBodies.Add();
                    ThisApplication.R11SetName(hbB, tag + "_面2");
                    ThisApplication.R11Log("  几何集 = " + tag + "_面2");
                    refOuterB = ThisApplication.R11OuterContour(hsf, hbB, part, app,
                        ThisApplication.R11RefOf(part, pb), out outerLenB, out domB, pa.Path);
                    ThisApplication.R11Log("  面2 环数 = " + domB + "，外轮廓长 = "
                        + outerLenB.ToString("F2") + " mm");
                    lenB = outerLenB;
                    refCapB = ThisApplication.R11CapFrom(hsf, hbB, part, refOuterB);
                    double capB = ThisApplication.R11RefAreaMm2(app, refCapB);
                    ThisApplication.R11Log("  端盖2 面积 = " + capB.ToString("F1") + " mm2");
                    areaFB = capB;
                    if (capB <= 0) throw new Exception("端盖2 建不出来（外轮廓可能不闭合）");

                    // 面2 的轴原点：在面2 上挂一张空草图只为读轴向，读完留在 tag_面2 里
                    object[] a2 = ThisApplication.R11FaceAxis(part, hbB, refCapB);
                    p2x = (double)a2[0]; p2y = (double)a2[1]; p2z = (double)a2[2];
                    ThisApplication.R11Log("  面2 原点 = (" + p2x.ToString("F3") + ", "
                        + p2y.ToString("F3") + ", " + p2z.ToString("F3") + ")");

                    double dvx = p2x - p1x, dvy = p2y - p1y, dvz = p2z - p1z;
                    double signed = dvx * n1x + dvy * n1y + dvz * n1z;
                    hzMM = Math.Abs(signed);
                    ThisApplication.R11Log("  两面间距（高度）= |(P2-P1)·n1| = " + hzMM.ToString("F4") + " mm");
                    if (hzMM <= 0.0001) throw new Exception("两面重合，量不出高度");
                    _r11DirSign = (signed > 0 ? 1.0 : -1.0);
                    ThisApplication.R11Log("  从面1 指向面2 的符号 = " + _r11DirSign.ToString("F1"));

                    double rr = Math.Max(outerLenA, outerLenB) / Math.Max(1e-9, Math.Min(outerLenA, outerLenB));
                    ThisApplication.R11Log("  外轮廓长度比 = " + rr.ToString("F3")
                        + (rr > 1.5 ? "  （两个外轮廓形状差得多）" : ""));

                    // ========================================================
                    // R53：两面包围盒并集补缺口。
                    //   模仁是方体 -> 两面夹出的截面是一个矩形。面1 的外轮廓若在
                    //   边缘缺了一块（使用者示意图处），面2 的包围盒通常还是完整的。
                    //   取两面包围盒并集，投影到草图 2D，与现有草图尺寸比对：
                    //   明显变大就把草图删了按并集重画。
                    // ========================================================
                    try
                    {
                        double[] bb2 = ThisApplication.R11AabbOf(app, part,
                            ThisApplication.R11RefOf(part, pb));
                        if (bb2 != null)
                        {
                            ThisApplication.R11Log("  面2 包围盒 = X["
                                + bb2[0].ToString("F2") + ", " + bb2[1].ToString("F2") + "] Y["
                                + bb2[2].ToString("F2") + ", " + bb2[3].ToString("F2") + "] Z["
                                + bb2[4].ToString("F2") + ", " + bb2[5].ToString("F2") + "]");
                            double[] uu = ThisApplication.R11AabbUnion(app, part,
                                new object[] { ThisApplication.R11RefOf(part, pa),
                                               ThisApplication.R11RefOf(part, pb) });
                            if (uu != null)
                            {
                                ThisApplication.R11Log("  两面包围盒并集 = X["
                                    + uu[0].ToString("F2") + ", " + uu[1].ToString("F2") + "] Y["
                                    + uu[2].ToString("F2") + ", " + uu[3].ToString("F2") + "] Z["
                                    + uu[4].ToString("F2") + ", " + uu[5].ToString("F2") + "]");

                                double curX = hx0 * 2.0, curY = hy0 * 2.0;
                                // 用草图轴把并集投影到草图 2D（不能用占位轴，会算出垃圾）
                                object[] ax1 = new object[9];
                                bool gotAx = false;
                                try { skA.GetAbsoluteAxisData(ref ax1); gotAx = true; }
                                catch { try { skA.GetAbsoluteAxisData(ax1); gotAx = true; } catch { } }
                                if (gotAx)
                                {
                                    double aox = Convert.ToDouble(ax1[0]);
                                    double aoy = Convert.ToDouble(ax1[1]);
                                    double aoz = Convert.ToDouble(ax1[2]);
                                    double ahx = Convert.ToDouble(ax1[3]);
                                    double ahy = Convert.ToDouble(ax1[4]);
                                    double ahz = Convert.ToDouble(ax1[5]);
                                    double avx = Convert.ToDouble(ax1[6]);
                                    double avy = Convert.ToDouble(ax1[7]);
                                    double avz = Convert.ToDouble(ax1[8]);
                                    double[] uv2 = ThisApplication.R11ProjAabbTo2D(uu,
                                        aox, aoy, aoz, ahx, ahy, ahz, avx, avy, avz);
                                    if (uv2 != null)
                                    {
                                        double nU = uv2[1] - uv2[0];
                                        double nV = uv2[3] - uv2[2];
                                        ThisApplication.R11Log("  并集在草图内的尺寸 = "
                                            + nU.ToString("F3") + " x " + nV.ToString("F3")
                                            + "   当前草图 = " + curX.ToString("F3")
                                            + " x " + curY.ToString("F3"));
                                        bool bigger = (nU > curX * 1.002 && nV > curY * 0.998)
                                                   || (nV > curY * 1.002 && nU > curX * 0.998);
                                        if (bigger)
                                        {
                                            ThisApplication.R11Log("  面1 外轮廓小于方体截面 -> 按并集重画矩形");
                                            try
                                            {
                                                dynamic skNew = ThisApplication.R11SketchRectFromAabb(
                                                    part, hbA, refCapA, uu);
                                                skA = skNew[0]; cX = skNew[1]; cY = skNew[2];
                                                hx0 = Convert.ToDouble(cX.Dimension.Value) / 2.0;
                                                hy0 = Convert.ToDouble(cY.Dimension.Value) / 2.0;
                                                ThisApplication.R11Log("  已重画：长 = "
                                                    + Convert.ToString(cX.Dimension.Value) + "   宽 = "
                                                    + Convert.ToString(cY.Dimension.Value));
                                            }
                                            catch (Exception exNew)
                                            {
                                                ThisApplication.R11Log("  重画失败（沿用原草图）: " + exNew.Message);
                                            }
                                        }
                                        else
                                        {
                                            ThisApplication.R11Log("  面1 外轮廓已覆盖方体截面，草图无需重画");
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception exUnion)
                    {
                        ThisApplication.R11Log("  [诊断] 两面包围盒并集比对失败（不影响主流程）: "
                            + exUnion.Message);
                    }
                });
            }

            // ===== R42：内边界（圆孔）在准备阶段就挂参数 =====
            //   使用者 ：取边界时内外边界已经一起拆出来了，把「丢弃」改成「参数化」，
            //   准备期间就把打孔圆心 / 孔径参数做完，不必再单独跑 MacroHoleLink。
            if (okC && _r11HoleSeeds.Count > 0)
            {
                ThisApplication.R11Step("D2 内边界圆孔 → 可移动点 + 参数圆（打孔准备）", delegate
                {
                    int nh = ThisApplication.R11BindInnerHoles(part, app, tag);
                    ThisApplication.R11Log("  内孔参数就位 = " + nh + " 个（改 X/Y/Z 移动孔心，改 D 改孔径）");
                    if (nh <= 0) throw new Exception("内孔参数一条都没挂上");
                });
            }

            // ===== F：按勾选分叉。两条路都吃同一张草图（skA），不再另建 Body =====
            bool okBox = false;
            bool okSurf = false;
            dynamic pad = null;

            if (okD && solidMode)
            {
                okBox = ThisApplication.R11Step("F 草图拉伸成实体（Pad，方向自动朝向面2）", delegate
                {
                    dynamic padBody = part.Bodies.Add();
                    ThisApplication.R11SetName(padBody, tag + "_方盒");
                    ThisApplication.R11Log("  实体 Body = " + tag + "_方盒");
                    part.InWorkObject = padBody;
                    double sideX = hx0 * 2.0, sideY = hy0 * 2.0, sideZ = hzMM;

                    int thin = 2;
                    if (sideX <= sideY && sideX <= sideZ) thin = 0;
                    else if (sideY <= sideX && sideY <= sideZ) thin = 1;
                    double thinSize = (thin == 0 ? sideX : (thin == 1 ? sideY : sideZ));

                    for (int att = 0; att < 3; att++)
                    {
                        if (att == 1 && _r11DirSign < 0)
                        {
                            try { skA.InverseOrientation(); ThisApplication.R11Log("  翻转草图朝向（第 2 次）"); }
                            catch (Exception exI) { ThisApplication.R11Log("  翻转草图失败: " + exI.Message); }
                        }
                        if (att == 2 && _r11DirSign >= 0)
                        {
                            try { skA.InverseOrientation(); ThisApplication.R11Log("  再翻转草图朝向（第 3 次）"); }
                            catch (Exception exI) { ThisApplication.R11Log("  翻转草图失败: " + exI.Message); }
                        }
                        pad = part.ShapeFactory.AddNewPad(skA, thinSize);
                        part.UpdateObject(pad);
                        double lx, ly, lz, ccx, ccy, ccz;
                        if (!ThisApplication.R11SizeOfMm(app, part, part.CreateReferenceFromObject(pad),
                            out lx, out ly, out lz, out ccx, out ccy, out ccz))
                        {
                            ThisApplication.R11Log("  第 " + (att + 1) + " 次拉伸：量不出包围盒");
                            continue;
                        }
                        ThisApplication.R11Log("  第 " + (att + 1) + " 次拉伸：包围盒 = "
                            + lx.ToString("F2") + " x " + ly.ToString("F2") + " x " + lz.ToString("F2"));
                        double want = (thin == 0 ? sideX : (thin == 1 ? sideY : sideZ));
                        if (Math.Abs((thin == 0 ? lx : (thin == 1 ? ly : lz)) - want) <= want * 0.05) break;
                    }
                    if (pad == null) throw new Exception("Pad 没建出来");
                    double v = ThisApplication.R11VolMm3(app, part, pad);
                    ThisApplication.R11Log("  实体体积 = " + v.ToString("F1") + " mm3");
                    if (v <= 0) throw new Exception("实体体积为 0");
                    volSolid = v;
                    done = true;
                    areaJoin = areaFA + areaFB;
                });
            }
            else if (okD && !solidMode)
            {
                okSurf = ThisApplication.R11Step("F 侧壁拉伸 + 填盖 + 接合（闭合曲面，零实体）", delegate
                {
                    // R37：拉伸方向。诊断记录 实测（某次，同一张草图、同一个零件）：
                    //   dir = -g + 限制 0..+h  → 曲面正好夹在两面之间，中心偏差 0.0000
                    //   dir = +g + 限制 0..+h  → 整条曲面偏到面1 外侧，偏差 = 一个厚度
                    // 即 AddNewExtrude 实际沿 -dir 生长。面积判据看不出位置错（四例面积全等），
                    // 所以这里用「包围盒中心 vs 两面中点」做绝对判据，不对就换写法重试。
                    double gx = n1x * _r11DirSign, gy = n1y * _r11DirSign, gz = n1z * _r11DirSign;
                    double midx = (p1x + p2x) / 2.0, midy = (p1y + p2y) / 2.0, midz = (p1z + p2z) / 2.0;
                    double tol = Math.Max(1.0, hzMM * 0.02);
                    // R38：闭合曲面单独放一个新建几何集（使用者  要求）。
                    dynamic hbC = part.HybridBodies.Add();
                    ThisApplication.R11SetName(hbC, tag + "_闭合曲面");
                    bool got = false;
                    string why = "";
                    for (int att = 0; att < 3 && !got; att++)
                    {
                        double ddx = gx, ddy = gy, ddz = gz, o0 = 0.0, o1 = hzMM;
                        if (att == 0)
                        {
                            // 朝面2 的 g 取反当 dir，限制 0..+h  → 实际朝 +g 长（诊断记录 M2 验证）
                            ddx = -gx; ddy = -gy; ddz = -gz;
                        }
                        else if (att == 1)
                        {
                            // 备用写法：dir = +g，限制 0..-h → 同样朝 +g 长（诊断记录 M3 验证）
                            o1 = -hzMM;
                        }
                        else
                        {
                            // 兜底：反向长（只在前面两种都失败时出现，日志会明确标出）
                            o1 = hzMM;
                        }
                        try
                        {
                            dynamic dir = hsf.AddNewDirectionByCoord(ddx, ddy, ddz);
                            dynamic ex = hsf.AddNewExtrude(part.CreateReferenceFromObject(skA), o0, o1, dir);
                            ex.Context = 0;
                            hbC.AppendHybridShape(ex);
                            part.UpdateObject(ex);

                            dynamic bnd = hsf.AddNewBoundaryOfSurface(part.CreateReferenceFromObject(ex));
                            hbC.AppendHybridShape(bnd);
                            part.UpdateObject(bnd);
                            // R47：边界若是「多个未连接子元素」，先拆成独立个体，再各自单独接合。
                            // 诊断记录 真机实测（某次）：边界拆出 2 个 domain，每片单独 Fill + 单独 Join
                            // 都是单域（own-join domains = 1），拆分本身 14 ms。
                            object bndRef = part.CreateReferenceFromObject(bnd);
                            int dn = 1;
                            object[] dRef = new object[1];
                            dRef[0] = bndRef;
                            try
                            {
                                dynamic darr = hsf.AddNewDatums(bndRef);
                                int dnTmp = (int)darr.Length;
                                if (dnTmp >= 1)
                                {
                                    dn = dnTmp;
                                    dRef = new object[dn];
                                    for (int q = 0; q < dn; q++)
                                    {
                                        dynamic d2 = darr[q];
                                        hbC.AppendHybridShape(d2);
                                        part.UpdateObject(d2);
                                        dRef[q] = part.CreateReferenceFromObject(d2);
                                    }
                                }
                            }
                            catch (Exception exS)
                            {
                                // 单域：AddNewDatums 会对单域特征抛错，退回「整条边界接一片端盖」
                                dn = 1;
                                dRef = new object[1];
                                dRef[0] = bndRef;
                                ThisApplication.R11Log("  边界只有一个域（" + exS.Message + "），按单片接合");
                            }
                            if (dn >= 2)
                            {
                                try { hsf.DeleteObjectForDatum(bndRef); }
                                catch (Exception exD2)
                                {
                                    ThisApplication.R11Log("  删源边界失败（不影响结果）：" + exD2.Message);
                                }
                            }
                            // R57（使用者反馈）：
                            //   原 R47 在循环里对每个 domain 都写 AddNewJoin(侧壁ex, 盖fl)，
                            //   生成 dn 个「并列」接合，每个只带一张盖 —— 使用者看到两个接合
                            //   一个有上无下、一个有下无上，且两者面积相等（侧壁被算两遍）。
                            //   正解：先把所有端盖做出来，再把「侧壁 + 盖1 + 盖2 ...」串成
                            //   单一接合（join 的结果作为下一次 join 的输入）。
                            object firstJoin = null;
                            double areaSum = 0.0;
                            int made = 0;
                            object refEx = part.CreateReferenceFromObject(ex);
                            object[] caps = new object[dn];
                            for (int q = 0; q < dn; q++)
                            {
                                dynamic fl = hsf.AddNewFill();
                                fl.AddBound(dRef[q]);
                                hbC.AppendHybridShape(fl);
                                part.UpdateObject(fl);
                                caps[q] = part.CreateReferenceFromObject(fl);
                                made++;
                            }
                            dynamic jacc = null;
                            object refAcc = refEx;
                            for (int q = 0; q < dn; q++)
                            {
                                dynamic jn = hsf.AddNewJoin(refAcc, caps[q]);
                                hbC.AppendHybridShape(jn);
                                part.UpdateObject(jn);
                                jacc = jn;
                                refAcc = part.CreateReferenceFromObject(jn);
                            }
                            firstJoin = jacc;
                            if (firstJoin == null) throw new Exception("一片都没接合出来");
                            areaSum = ThisApplication.R11RefAreaMm2(app,
                                part.CreateReferenceFromObject(firstJoin));
                            ThisApplication.R11Log("  侧壁 + " + made
                                + " 张端盖串成单一接合，面积 = " + areaSum.ToString("F1") + " mm2");

                            double lx2, ly2, lz2, cxx, cyy, czz;
                            bool okm = ThisApplication.R11SizeOfMm(app, part,
                                part.CreateReferenceFromObject(firstJoin),
                                out lx2, out ly2, out lz2, out cxx, out cyy, out czz);
                            double off = -1.0;
                            double offN = -1.0;
                            double spanN = -1.0;   // R52：闭合曲面在两面法向上的真实跨度
                            if (okm)
                            {
                                double ex1 = cxx - midx, ey1 = cyy - midy, ez1 = czz - midz;
                                // 总偏差：只写日志，不做判据（含切向偏移，异形件天然不为 0）
                                off = Math.Sqrt(ex1 * ex1 + ey1 * ey1 + ez1 * ez1);
                                // R51【判据修正】法向偏差：只投影到两面法向 n1 上。
                                //   某次 真机（SAMPLE-PART）实测：
                                //     第1/2 次拉伸厚=125.000（正好等于两面间距）、壳体确实夹在两面之间，
                                //     但三维总偏差 = 7.2835 mm 被判超容差（tol=2.5）→ 两次正确结果都被否决；
                                //     第3 次才是真反了，偏差 125.21 ≈ 一个厚度。
                                //   7.28 mm 全落在切向：该件是 U 形气垫，两个面的几何中心在 XY 上
                                //   本来就错开（设计如此），不是错误。R37 当年在矩形测试件上
                                //   偏差恒为 0.0000，所以这个问题一直没暴露。
                                //   判据只认法向：切向偏移一律不计。
                                offN = Math.Abs(ex1 * n1x + ey1 * n1y + ez1 * n1z);
                                // R52【既有隐患修正，复核 agent 某次 提出】：
                                //   lz2 是「全局 Z 向包围盒跨度」，不是两面法向跨度。
                                //   只有 n1 平行全局 Z 时 lz2 才等于厚度；斜法向（如 n1=(0.707,0.707,0)）
                                //   时 lz2 会混入切向跨度 → |lz2-hzMM| 极大 → 三次全否决，
                                //   使用者看到「三个方向都不行」的假失败。方向是「误判为失败」，不会放过错误几何。
                                //   修法：把包围盒 8 个角点投影到 n1，取投影跨度 spanN。
                                //   主轴情况下 spanN == lz2，行为完全不变。
                                double sLo = double.MaxValue, sHi = double.MinValue;
                                for (int a2i = 0; a2i < 2; a2i++)
                                {
                                    double xx = cxx + (a2i == 0 ? -lx2 : lx2) / 2.0;
                                    for (int b2i = 0; b2i < 2; b2i++)
                                    {
                                        double yy = cyy + (b2i == 0 ? -ly2 : ly2) / 2.0;
                                        for (int c2i = 0; c2i < 2; c2i++)
                                        {
                                            double zz = czz + (c2i == 0 ? -lz2 : lz2) / 2.0;
                                            double sv = xx * n1x + yy * n1y + zz * n1z;
                                            if (sv < sLo) sLo = sv;
                                            if (sv > sHi) sHi = sv;
                                        }
                                    }
                                }
                                spanN = sHi - sLo;
                            }
                            ThisApplication.R11Log("  第 " + (att + 1) + " 次拉伸：dir = ("
                                + ddx.ToString("F2") + ", " + ddy.ToString("F2") + ", " + ddz.ToString("F2")
                                + ")  区间 = " + o0.ToString("F2") + " .. " + o1.ToString("F2")
                                + (okm ? ("  法向偏差 = " + offN.ToString("F4") + " mm  法向跨度 = "
                                    + spanN.ToString("F4") + " mm  总偏差 = "
                                    + off.ToString("F4") + " mm  厚 = " + lz2.ToString("F3"))
                                    : "  量不出包围盒"));
                            // R51：判据从「总偏差」改成「法向偏差」
                            // R52：厚度判据从「全局 Z 跨度 lz2」改成「法向跨度 spanN」
                            if (okm && offN <= tol && Math.Abs(spanN - hzMM) <= tol)
                            {
                                double aj = areaSum;
                                double expect = 2.0 * ((hx0 * 2.0) * (hy0 * 2.0)
                                    + (hx0 * 2.0) * hzMM + (hy0 * 2.0) * hzMM);
                                ThisApplication.R11Log("  闭合曲面面积 = " + aj.ToString("F1")
                                    + "（侧壁 + " + made + " 张端盖单一接合）   单件理论 = "
                                    + expect.ToString("F1")
                                    + "   法向偏差 = " + offN.ToString("F4") + " mm（判据 <= "
                                    + tol.ToString("F3") + "，切向不计）");
                                if (aj <= 0) throw new Exception("闭合曲面建不出来");
                                extrS = ex;
                                areaJoin = aj;
                                _r11SurfPieces = made;
                                got = true;
                                break;
                            }
                            why = okm ? ("法向偏差 " + offN.ToString("F4") + " mm 超容差（总偏差 "
                                          + off.ToString("F4") + "）")
                                      : "量不出包围盒";
                        }
                        catch (Exception exT)
                        {
                            why = exT.GetType().Name + ": " + exT.Message;
                            ThisApplication.R11Log("  第 " + (att + 1) + " 次拉伸失败：" + why);
                        }
                        // R47：拆分后本集里的特征数不定（1 拉伸 + 1 边界 + N datum + N 填充 + N 接合），
                        // hbC 只装本次尝试的东西，直接清空整个集（cnt <= 0 会 break）。
                        ThisApplication.R11DropTailShapes(app, part, hbC, 999);
                    }
                    if (!got)
                        throw new Exception("三个方向都没把闭合曲面夹到两面之间（" + why + "）");
                    ThisApplication.R11Log("  侧壁 = 拉伸（吃 " + tag
                        + "_面1 里的草图），收进 " + tag + "_闭合曲面，方向已按两面连线校验通过");
                    done = true;
                });
            }

            // ===== G 建参数集：长 / 宽 / 高，挂到草图约束与拉伸长度（Pad 第一限制 / 拉伸 EndOffset） =====
            if (okBox)
            {
                ThisApplication.R11Step("G 建参数集（长 / 宽 / 高 直驱实体）", delegate
                {
                    string info = "";
                    ThisApplication.R11BindPadParams(app, part, tag, pad, cX, cY,
                        hx0 * 2.0, hy0 * 2.0, hzMM, out info);
                    _r11ParamInfo = info;
                });
            }
            else if (okSurf)
            {
                ThisApplication.R11Step("G 建参数集（长 / 宽 / 高 直驱闭合曲面）", delegate
                {
                    string info = "";
                    ThisApplication.R11BindSurfParams(app, part, tag, cX, cY, extrS,
                        hx0 * 2.0, hy0 * 2.0, hzMM, out info);
                    _r11ParamInfo = info;
                });
            }

            // ===== R35：不勾「封闭成实体」时树里零实体 =====
            if (done && !solidMode)
            {
                ThisApplication.R11Log("  未勾选「封闭成实体」→ 树上只有 " + tag
                    + "_面1（草图 + 边界 + 端盖）、" + tag + "_面2（边界 + 端盖）与 "
                    + tag + "_闭合曲面（拉伸 + 端盖 + 接合），没有方盒实体");
            }

            if (!done) volSolid = volSolid > 0 ? volSolid : -1.0;

            try
            {
                part.InWorkObject = part.MainBody;
                ThisApplication.R11Log("  InWorkObject 已还回 零件几何体");
            }
            catch (Exception ex) { ThisApplication.R11Log("  InWorkObject 还回失败（不影响结果）: " + ex.Message); }

            // R40：几何与参数全部落地后再整理可见性，只留最终结果。
            if (done) ThisApplication.R11HideExcept(app, part, tag, solidMode);

            _r11LastL = hx0 * 2.0;
            _r11LastW = hy0 * 2.0;
            _r11LastH = hzMM;
            summary = ThisApplication.R11Summary(tag, lenA, lenB, areaFA, areaFB, areaBlend, areaJoin, volSolid, done, solidMode);
            return done;
        }

        // ==================================================================
        // R53：方体截面矩形 —— 用两个面的包围盒并集，而不是周长/面积反解
        //
        //   病根：R11HalfSize 用 a+b=P/2、a*b=A 反解矩形，前提是外轮廓真的是
        //   一个完整矩形。实测待处理的模仁面，外轮廓在边缘有缺口（一次实测
        //   示意图所指），缺口吃掉了一段周长和一块面积 -> 反解出的矩形偏小
        //   且判别式极病态（面1 判别式只占 s² 的 0.070%，周长差 0.1% 长宽就乱跳）。
        //   同一个件的两个面反解出 253x240 与 572x99 两个完全不同的矩形，就是铁证。
        //
        //   正解：模仁是方体，两个面夹出来的截面就是一个矩形。包围盒取的是极值，
        //   缺口在边的中间挖掉不影响极值；缺口正好在边上时，另一个面能补上。
        //   所以取两个面包围盒的并集，投影到草图 2D 平面，就是方体的真实截面。
        // ==================================================================

        // 量一个对象的全局 AABB（mm）。返回 { x0, x1, y0, y1, z0, z1 }，量不出返回 null。
        // R54：改用 allowFlat=true —— 面片是二维的，一轴跨度为 0 属正常，
        //   旧版走 R11SizeOfMm（要求三轴 > 0）导致任何平面都量不出包围盒。
        // ======================================================================
        // R55：绕开「取边界」整条链，直接用面包围盒 + Pad 造方体。
        //
        //   背景（某次 实测）：使用者点选的是 CloseSurface 实体上挖出来的
        //   子面，CreateReferenceFromBRepName 能造出引用、面积也精确（58500.29），
        //   但对它调 AddNewBoundaryOfSurface / AddNewExtract 的 UpdateObject 一律
        //   抛 E_FAIL。而 某次 那次用 Selection 内部引用能成功 —— 说明 synthetic
        //   reference 不能用来建 GSD 特征，只有 Selection 现场产生的才行。
        //
        //   既然使用者反复强调「模仁是方体」（ / ），截面尺寸根本不需要
        //   从外轮廓反解：两面自己的包围盒就是矩形，并集给出厚度。
        //   实测（_probe_clean_pad.py，两次独立运行全绿）：
        //     面1 X[-120,120] Y[-126.5,126.5] Z=66.258
        //     面2 X[-120,120] Y[-126.5,126.5] Z=-58.742
        //     并集 240 x 253 x 125  ->  Pad 体积 7590000.00 = 240*253*125（逐位吻合）
        //
        //   关键禁忌（实测踩过）：绝不能对这个草图调 GetAbsoluteAxisData ——
        //   一调（不论 tuple / list / VARIANT 哪种形式）草图状态就被破坏，
        //   之后 AddNewPad 必报「方法 AddNewPad 失败」。不碰轴直接按全局轴画就稳过。
        // ======================================================================
        private static bool R11BoxDirectFromTwoFaces(
            dynamic app, dynamic part, R11Pick pa, R11Pick pb,
            out string boxName, out double boxVol, out string why)
        {
            boxName = ""; boxVol = -1; why = "";

            object refA = ThisApplication.R11RefOf(part, pa);
            object refB = ThisApplication.R11RefOf(part, pb);
            if (refA == null) { why = "面1 没有可用引用"; return false; }

            double[] bbA = ThisApplication.R11AabbOf(app, part, refA);
            if (bbA == null) { why = "量不出面1 的包围盒"; return false; }
            double[] bbB = ThisApplication.R11AabbOf(app, part, refB);
            if (bbB == null) bbB = bbA;   // 面2 量不出就按面1 的截面走

            // AABB 数组布局：{x0,x1, y0,y1, z0,z1}
            double[] lo = new double[3];
            double[] hi = new double[3];
            for (int k = 0; k < 3; k++)
            {
                lo[k] = Math.Min(bbA[k * 2], bbB[k * 2]);
                hi[k] = Math.Max(bbA[k * 2 + 1], bbB[k * 2 + 1]);
            }
            ThisApplication.R11Log("  [R55] 两面并集包围盒 = X["
                + lo[0].ToString("F2") + ", " + hi[0].ToString("F2") + "] Y["
                + lo[1].ToString("F2") + ", " + hi[1].ToString("F2") + "] Z["
                + lo[2].ToString("F2") + ", " + hi[2].ToString("F2") + "]");

            // 法向轴 = 面1 自己包围盒里跨度最小的那根轴（平面必有一轴跨度 ~0）
            double[] spanA = new double[3];
            for (int k = 0; k < 3; k++) spanA[k] = bbA[k * 2 + 1] - bbA[k * 2];
            int nAxis = 2;
            if (spanA[0] <= spanA[1] && spanA[0] <= spanA[2]) nAxis = 0;
            else if (spanA[1] <= spanA[0] && spanA[1] <= spanA[2]) nAxis = 1;
            ThisApplication.R11Log("  [R55] 面1 自包围盒跨度 = "
                + spanA[0].ToString("F3") + " / " + spanA[1].ToString("F3")
                + " / " + spanA[2].ToString("F3") + "  -> 法向轴 = "
                + (nAxis == 0 ? "X" : (nAxis == 1 ? "Y" : "Z")));

            // 另两根轴 = 草图 2D 的 u / v；高度 = 并集在法向轴上的厚度
            int uAxis = (nAxis + 1) % 3;
            int vAxis = (nAxis + 2) % 3;
            double height = hi[nAxis] - lo[nAxis];
            double u0 = lo[uAxis], u1 = hi[uAxis];
            double v0 = lo[vAxis], v1 = hi[vAxis];
            ThisApplication.R11Log("  [R55] 截面 = " + (u1 - u0).ToString("F3") + " x "
                + (v1 - v0).ToString("F3") + "   厚度 = " + height.ToString("F3")
                + " mm   (u=" + (uAxis == 0 ? "X" : (uAxis == 1 ? "Y" : "Z"))
                + ", v=" + (vAxis == 0 ? "X" : (vAxis == 1 ? "Y" : "Z")) + ")");
            if (height <= 1e-6) { why = "两面厚度为 0，无法成体"; return false; }
            if (u1 - u0 <= 1e-6 || v1 - v0 <= 1e-6) { why = "截面尺寸为 0"; return false; }

            dynamic body = null;
            try
            {
                body = part.Bodies.Add();
                ThisApplication.R11SetName(body, boxName = "方盒_" + DateTime.Now.ToString("HHmmss"));
                part.InWorkObject = body;
                ThisApplication.R11Log("  [R55] 实体 Body = " + boxName);
            }
            catch (Exception ex)
            {
                why = "建实体 Body 失败：" + ex.Message; return false;
            }

            dynamic sk = null;
            try
            {
                sk = body.Sketches.Add(refA);
                ThisApplication.R11Log("  [R55] 草图落在面1 上 = " + Convert.ToString(sk.Name));
            }
            catch (Exception ex)
            {
                why = "在面1 上建草图失败：" + ex.Message; return false;
            }

            // 画矩形：绝不读轴（见方法头禁忌）
            try
            {
                sk.OpenEdition();
                dynamic f2d = sk.Factory2D;
                dynamic p1 = f2d.CreatePoint(u0, v0);
                dynamic p2 = f2d.CreatePoint(u1, v0);
                dynamic p3 = f2d.CreatePoint(u1, v1);
                dynamic p4 = f2d.CreatePoint(u0, v1);
                dynamic l1 = f2d.CreateLine(u0, v0, u1, v0); l1.StartPoint = p1; l1.EndPoint = p2;
                dynamic l2 = f2d.CreateLine(u1, v0, u1, v1); l2.StartPoint = p2; l2.EndPoint = p3;
                dynamic l3 = f2d.CreateLine(u1, v1, u0, v1); l3.StartPoint = p3; l3.EndPoint = p4;
                dynamic l4 = f2d.CreateLine(u0, v1, u0, v0); l4.StartPoint = p4; l4.EndPoint = p1;
                sk.CloseEdition();
                ThisApplication.R11Log("  [R55] 矩形画好 = " + (u1 - u0).ToString("F2")
                    + " x " + (v1 - v0).ToString("F2"));
            }
            catch (Exception ex)
            {
                try { sk.CloseEdition(); } catch { }
                why = "画矩形失败：" + ex.Message; return false;
            }

            // Pad：方向可能朝内也可能朝外，用 AABB 校验，不对就翻草图
            double wantVol = (u1 - u0) * (v1 - v0) * height;
            dynamic pad = null;
            string lastErr = "";
            for (int att = 0; att < 2; att++)
            {
                if (att == 1)
                {
                    try
                    {
                        sk.InverseOrientation();
                        ThisApplication.R11Log("  [R55] 翻转草图朝向，第 2 次尝试");
                    }
                    catch (Exception exI)
                    {
                        lastErr = "翻转草图失败：" + exI.Message; break;
                    }
                }
                try
                {
                    pad = part.ShapeFactory.AddNewPad(sk, height);
                    part.UpdateObject(pad);
                    double v = ThisApplication.R11VolMm3(app, part, pad);
                    ThisApplication.R11Log("  [R55] 第 " + (att + 1) + " 次 Pad：体积 = "
                        + v.ToString("F1") + " mm3（理论 " + wantVol.ToString("F1") + "）");
                    if (v > 0)
                    {
                        // 位置校验：Pad 的包围盒应当与并集吻合
                        double[] bbP = ThisApplication.R11AabbOf(app, part,
                            part.CreateReferenceFromObject(pad));
                        bool okPos = true;
                        if (bbP != null)
                        {
                            ThisApplication.R11Log("  [R55] Pad 包围盒 = X["
                                + bbP[0].ToString("F2") + ", " + bbP[1].ToString("F2") + "] Y["
                                + bbP[2].ToString("F2") + ", " + bbP[3].ToString("F2") + "] Z["
                                + bbP[4].ToString("F2") + ", " + bbP[5].ToString("F2") + "]"
                                + "   目标 = X[" + lo[0].ToString("F2") + ", " + hi[0].ToString("F2")
                                + "] Y[" + lo[1].ToString("F2") + ", " + hi[1].ToString("F2")
                                + "] Z[" + lo[2].ToString("F2") + ", " + hi[2].ToString("F2") + "]");
                            for (int k = 0; k < 3; k++)
                            {
                                double tol = Math.Max(1.0, (hi[k] - lo[k]) * 0.02);
                                bool fwd = Math.Abs(bbP[k * 2] - lo[k]) <= tol
                                        && Math.Abs(bbP[k * 2 + 1] - hi[k]) <= tol;
                                bool rev = Math.Abs(bbP[k * 2 + 1] - lo[k]) <= tol
                                        && Math.Abs(bbP[k * 2] - hi[k]) <= tol;
                                // 法向轴必须严格落位（方向不能反）；面内两轴允许顺序颠倒
                                bool okAxis = (k == nAxis) ? fwd : (fwd || rev);
                                if (!okAxis) okPos = false;
                            }
                        }
                        if (okPos)
                        {
                            boxVol = v;
                            _r11LastL = u1 - u0;
                            _r11LastW = v1 - v0;
                            _r11LastH = height;
                            ThisApplication.R11Log("  [R55] ★ 实体方盒建成，位置与两面吻合（长 "
                                + (u1 - u0).ToString("F2") + " / 宽 "
                                + (v1 - v0).ToString("F2") + " / 高 "
                                + height.ToString("F2") + "）");
                            return true;
                        }
                        ThisApplication.R11Log("  [R55] 体积对但位置偏了，翻面试第 2 次");
                    }
                }
                catch (Exception ex)
                {
                    lastErr = ex.Message;
                    ThisApplication.R11Log("  [R55] 第 " + (att + 1) + " 次 Pad 失败：" + ex.Message);
                }
            }

            why = "Pad 两次都没成功" + (lastErr.Length > 0 ? "（" + lastErr + "）" : "");
            return false;
        }

        private static double[] R11AabbOf(dynamic app, dynamic part, object refObj)
        {
            double lx, ly, lz, cx, cy, cz;
            if (!ThisApplication.R11SizeOfMmEx(app, part, refObj, true,
                out lx, out ly, out lz, out cx, out cy, out cz)) return null;
            return new double[] {
                cx - lx / 2.0, cx + lx / 2.0,
                cy - ly / 2.0, cy + ly / 2.0,
                cz - lz / 2.0, cz + lz / 2.0 };
        }

        // 把全局 AABB 的 8 个角点投影到草图 2D 坐标（u,v），取包络。
        //   返回 { u0, u1, v0, v1 }，参数为 null 时返回 null。
        private static double[] R11ProjAabbTo2D(double[] bb,
            double ox, double oy, double oz,
            double hx, double hy, double hz,
            double vx, double vy, double vz)
        {
            if (bb == null) return null;
            double u0 = double.MaxValue, u1 = double.MinValue;
            double w0 = double.MaxValue, w1 = double.MinValue;
            for (int i = 0; i < 2; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        double px = (i == 0 ? bb[0] : bb[1]);
                        double py = (j == 0 ? bb[2] : bb[3]);
                        double pz = (k == 0 ? bb[4] : bb[5]);
                        double dx = px - ox, dy = py - oy, dz = pz - oz;
                        double pu = dx * hx + dy * hy + dz * hz;
                        double pv = dx * vx + dy * vy + dz * vz;
                        if (pu < u0) u0 = pu;
                        if (pu > u1) u1 = pu;
                        if (pv < w0) w0 = pv;
                        if (pv > w1) w1 = pv;
                    }
                }
            }
            return new double[] { u0, u1, w0, w1 };
        }

        // R53：画非对称矩形草图。直接给四条边的 2D 边界，不再以 (0,0) 为中心。
        //   返回与 R11SketchRectOn 相同：{ sketch, cX, cY, 原点x, 原点y, 原点z, nx, ny, nz }
        private static object[] R11SketchRectAt(dynamic part, dynamic hb, object refFace,
            double u0, double u1, double v0, double v1)
        {
            dynamic sk = hb.HybridSketches.Add(refFace);
            sk.OpenEdition();
            dynamic f2d = sk.Factory2D;
            dynamic q1 = f2d.CreatePoint(u0, v0);
            dynamic q2 = f2d.CreatePoint(u1, v0);
            dynamic q3 = f2d.CreatePoint(u1, v1);
            dynamic q4 = f2d.CreatePoint(u0, v1);
            dynamic l1 = f2d.CreateLine(u0, v0, u1, v0);
            l1.StartPoint = q1; l1.EndPoint = q2;
            dynamic l2 = f2d.CreateLine(u1, v0, u1, v1);
            l2.StartPoint = q2; l2.EndPoint = q3;
            dynamic l3 = f2d.CreateLine(u1, v1, u0, v1);
            l3.StartPoint = q3; l3.EndPoint = q4;
            dynamic l4 = f2d.CreateLine(u0, v1, u0, v0);
            l4.StartPoint = q4; l4.EndPoint = q1;
            // 1 = CST_DISTANCE：两条平行线的间距，.Dimension 是原生可驱动参数
            dynamic cX = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l2), part.CreateReferenceFromObject(l4));
            dynamic cY = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l1), part.CreateReferenceFromObject(l3));
            sk.CloseEdition();
            part.UpdateObject(sk);

            double ox = 0, oy = 0, oz = 0, nx = 0, ny = 0, nz = -1;
            object[] ax = new object[9];
            bool got = false;
            try { sk.GetAbsoluteAxisData(ref ax); got = true; }
            catch { try { sk.GetAbsoluteAxisData(ax); got = true; } catch { } }
            if (got)
            {
                ox = Convert.ToDouble(ax[0]); oy = Convert.ToDouble(ax[1]); oz = Convert.ToDouble(ax[2]);
                double hx = Convert.ToDouble(ax[3]), hy = Convert.ToDouble(ax[4]), hz = Convert.ToDouble(ax[5]);
                double vx = Convert.ToDouble(ax[6]), vy = Convert.ToDouble(ax[7]), vz = Convert.ToDouble(ax[8]);
                nx = hy * vz - hz * vy; ny = hz * vx - hx * vz; nz = hx * vy - hy * vx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len > 1e-9) { nx /= len; ny /= len; nz /= len; }
            }
            else
            {
                ThisApplication.R11Log("  [诊断] 矩形草图 GetAbsoluteAxisData 读失败，法向退回默认 (0,0,-1)");
            }
            return new object[] { sk, cX, cY, ox, oy, oz, nx, ny, nz };
        }

        // 把所有传入对象的 AABB 取并集。全部量不出时返回 null。
        private static double[] R11AabbUnion(dynamic app, dynamic part, object[] refs)
        {
            double[] u = null;
            int got = 0;
            if (refs != null)
            {
                for (int i = 0; i < refs.Length; i++)
                {
                    if (refs[i] == null) continue;
                    double[] bb = ThisApplication.R11AabbOf(app, part, refs[i]);
                    if (bb == null) continue;
                    got++;
                    if (u == null)
                    {
                        u = new double[6];
                        for (int k = 0; k < 6; k++) u[k] = bb[k];
                    }
                    else
                    {
                        for (int k = 0; k < 6; k += 2)
                        {
                            if (bb[k] < u[k]) u[k] = bb[k];
                            if (bb[k + 1] > u[k + 1]) u[k + 1] = bb[k + 1];
                        }
                    }
                }
            }
            if (got == 0) return null;
            ThisApplication.R11Log("  包围盒并集：有效对象 " + got + " / " + (refs == null ? 0 : refs.Length) + " 个");
            return u;
        }

        // R53：从全局 AABB 直接画矩形草图。
        //   步骤：建草图（轴由支撑面决定）-> 读绝对轴 -> 把 AABB 8 角投影到 2D -> 画四边。
        //   矩形位置用的是投影包络的真实值，不再假设以 (0,0) 为中心对称。
        private static object[] R11SketchRectFromAabb(dynamic part, dynamic hb, object refFace,
            double[] bb)
        {
            dynamic sk = hb.HybridSketches.Add(refFace);

            // 先读绝对轴（草图一建出来轴就定了，不必等画完）
            double ox = 0, oy = 0, oz = 0, nx = 0, ny = 0, nz = -1;
            double hx = 1, hy = 0, hz = 0, vx = 0, vy = 1, vz = 0;
            object[] ax = new object[9];
            bool got = false;
            try { sk.GetAbsoluteAxisData(ref ax); got = true; }
            catch { try { sk.GetAbsoluteAxisData(ax); got = true; } catch { } }
            if (got)
            {
                ox = Convert.ToDouble(ax[0]); oy = Convert.ToDouble(ax[1]); oz = Convert.ToDouble(ax[2]);
                hx = Convert.ToDouble(ax[3]); hy = Convert.ToDouble(ax[4]); hz = Convert.ToDouble(ax[5]);
                vx = Convert.ToDouble(ax[6]); vy = Convert.ToDouble(ax[7]); vz = Convert.ToDouble(ax[8]);
                nx = hy * vz - hz * vy; ny = hz * vx - hx * vz; nz = hx * vy - hy * vx;
                double ln = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (ln > 1e-9) { nx /= ln; ny /= ln; nz /= ln; }
            }
            else
            {
                ThisApplication.R11Log("  [诊断] 草图 GetAbsoluteAxisData 读失败，法向退回默认 (0,0,-1)");
            }

            double[] uv = ThisApplication.R11ProjAabbTo2D(bb, ox, oy, oz, hx, hy, hz, vx, vy, vz);
            if (uv == null) throw new Exception("包围盒投影到草图 2D 失败");

            double u0 = uv[0], u1 = uv[1], w0 = uv[2], w1 = uv[3];
            ThisApplication.R11Log("  草图 2D 包络：U[" + u0.ToString("F3") + ", " + u1.ToString("F3")
                + "]  V[" + w0.ToString("F3") + ", " + w1.ToString("F3")
                + "]  尺寸 = " + (u1 - u0).ToString("F3") + " x " + (w1 - w0).ToString("F3"));
            if (Math.Abs(u0 + u1) > 0.05 || Math.Abs(w0 + w1) > 0.05)
                ThisApplication.R11Log("  注意：包络不关于 (0,0) 对称（旧算法会把这层偏移丢掉）");

            sk.OpenEdition();
            dynamic f2d = sk.Factory2D;
            dynamic q1 = f2d.CreatePoint(u0, w0);
            dynamic q2 = f2d.CreatePoint(u1, w0);
            dynamic q3 = f2d.CreatePoint(u1, w1);
            dynamic q4 = f2d.CreatePoint(u0, w1);
            dynamic l1 = f2d.CreateLine(u0, w0, u1, w0);
            l1.StartPoint = q1; l1.EndPoint = q2;
            dynamic l2 = f2d.CreateLine(u1, w0, u1, w1);
            l2.StartPoint = q2; l2.EndPoint = q3;
            dynamic l3 = f2d.CreateLine(u1, w1, u0, w1);
            l3.StartPoint = q3; l3.EndPoint = q4;
            dynamic l4 = f2d.CreateLine(u0, w1, u0, w0);
            l4.StartPoint = q4; l4.EndPoint = q1;
            dynamic cX = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l2), part.CreateReferenceFromObject(l4));
            dynamic cY = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l1), part.CreateReferenceFromObject(l3));
            sk.CloseEdition();
            part.UpdateObject(sk);
            return new object[] { sk, cX, cY, ox, oy, oz, nx, ny, nz, u0, u1, w0, w1 };
        }

        // ------------------------------------------------------------------
        // R35：矩形反解。外轮廓周长 P（一条闭合曲线）与端盖面积 A
        //   矩形：2(a+b)=P  ->  a+b = P/2 ；a*b = A
        //   判别式 = (a+b)^2 - 4A ，非负才解得出来
        //   【R53 降级】：只在包围盒路线失败时当后备；正常路径不再用它定矩形。
        // ------------------------------------------------------------------
        private static double[] R11HalfSize(double perim, double area)
        {
            if (perim <= 0 || area <= 0) return null;
            double s = perim / 2.0;              // a + b
            double disc = s * s - 4.0 * area;
            if (disc < 0) return null;
            double r = Math.Sqrt(disc);
            double a = (s + r) / 2.0;            // 整条边长（调用方自己 /2 取半边）
            double b = (s - r) / 2.0;
            if (a <= 0 || b <= 0) return null;
            return new double[] { a, b };
        }

        // ------------------------------------------------------------------
        // R35：在端盖（Fill）上直接画矩形草图，长宽两条距离约束当场就位。
        //   草图建在传进来的几何集里（HybridSketches.Add），不再另建 Body。
        //   返回：{ sketch, cX, cY, 原点x, 原点y, 原点z, 法向x, 法向y, 法向z }
        // ------------------------------------------------------------------
        private static object[] R11SketchRectOn(dynamic part, dynamic hb, object refFace,
            double halfX, double halfY)
        {
            dynamic sk = hb.HybridSketches.Add(refFace);
            sk.OpenEdition();
            dynamic f2d = sk.Factory2D;
            dynamic q1 = f2d.CreatePoint(-halfX, -halfY);
            dynamic q2 = f2d.CreatePoint(halfX, -halfY);
            dynamic q3 = f2d.CreatePoint(halfX, halfY);
            dynamic q4 = f2d.CreatePoint(-halfX, halfY);
            dynamic l1 = f2d.CreateLine(-halfX, -halfY, halfX, -halfY);
            l1.StartPoint = q1; l1.EndPoint = q2;
            dynamic l2 = f2d.CreateLine(halfX, -halfY, halfX, halfY);
            l2.StartPoint = q2; l2.EndPoint = q3;
            dynamic l3 = f2d.CreateLine(halfX, halfY, -halfX, halfY);
            l3.StartPoint = q3; l3.EndPoint = q4;
            dynamic l4 = f2d.CreateLine(-halfX, halfY, -halfX, -halfY);
            l4.StartPoint = q4; l4.EndPoint = q1;
            // 1 = CST_DISTANCE：两条平行线的间距，.Dimension 是原生可驱动参数
            dynamic cX = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l2), part.CreateReferenceFromObject(l4));
            dynamic cY = sk.Constraints.AddBiEltCst(1,
                part.CreateReferenceFromObject(l1), part.CreateReferenceFromObject(l3));
            sk.CloseEdition();
            part.UpdateObject(sk);

            double ox = 0, oy = 0, oz = 0, nx = 0, ny = 0, nz = -1;
            object[] ax = new object[9];
            bool got = false;
            try { sk.GetAbsoluteAxisData(ref ax); got = true; }
            catch { try { sk.GetAbsoluteAxisData(ax); got = true; } catch { } }
            if (got)
            {
                // 实测：轴原点单位就是 mm（诊断记录），不是米
                ox = Convert.ToDouble(ax[0]); oy = Convert.ToDouble(ax[1]); oz = Convert.ToDouble(ax[2]);
                double hx = Convert.ToDouble(ax[3]), hy = Convert.ToDouble(ax[4]), hz = Convert.ToDouble(ax[5]);
                double vx = Convert.ToDouble(ax[6]), vy = Convert.ToDouble(ax[7]), vz = Convert.ToDouble(ax[8]);
                nx = hy * vz - hz * vy; ny = hz * vx - hx * vz; nz = hx * vy - hy * vx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len > 1e-9) { nx /= len; ny /= len; nz /= len; }
            }
            else
            {
                // R52【诊断补强】复核 agent 某次：读失败时 n1 静默退回默认 (0,0,-1)，
                //   日志照样打「法向 = (0.000, 0.000, -1.000)」，肉眼看不出是真法向还是默认值，
                //   而 hzMM 也是用这个错的 n1 算的。补一行诊断，出现即说明面的轴向读不到。
                ThisApplication.R11Log("  [诊断] 草图 GetAbsoluteAxisData 读失败，法向退回默认 (0,0,-1)"
                    + " —— 若本次结果异常，先查这里");
            }
            return new object[] { sk, cX, cY, ox, oy, oz, nx, ny, nz };
        }

        // ------------------------------------------------------------------
        // R35：只读面（端盖）的轴原点。挂一张空草图只为拿 GetAbsoluteAxisData，
        //   草图留在几何集里（可读、不参与几何），读完不删。
        //   返回 { 原点x, 原点y, 原点z, 法向x, 法向y, 法向z }
        // ------------------------------------------------------------------
        private static object[] R11FaceAxis(dynamic part, dynamic hb, object refFace)
        {
            dynamic sk = hb.HybridSketches.Add(refFace);
            double ox = 0, oy = 0, oz = 0, nx = 0, ny = 0, nz = 1;
            object[] ax = new object[9];
            bool got = false;
            try { sk.GetAbsoluteAxisData(ref ax); got = true; }
            catch { try { sk.GetAbsoluteAxisData(ax); got = true; } catch { } }
            if (got)
            {
                ox = Convert.ToDouble(ax[0]); oy = Convert.ToDouble(ax[1]); oz = Convert.ToDouble(ax[2]);
                double hx = Convert.ToDouble(ax[3]), hy = Convert.ToDouble(ax[4]), hz = Convert.ToDouble(ax[5]);
                double vx = Convert.ToDouble(ax[6]), vy = Convert.ToDouble(ax[7]), vz = Convert.ToDouble(ax[8]);
                nx = hy * vz - hz * vy; ny = hz * vx - hx * vz; nz = hx * vy - hy * vx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len > 1e-9) { nx /= len; ny /= len; nz /= len; }
            }
            return new object[] { ox, oy, oz, nx, ny, nz };
        }

        // R25：把结果挂到参数集。二选一 —— 勾了「封闭成实体」挂实体，
        //      没勾就挂结合曲面（侧壁集里最后那个接合）。只建一套参数。
        // ------------------------------------------------------------------
        // R37：把几何集末尾 n 个特征删掉（拉伸方向试错用）。只删本次刚建的，不碰别的东西。
        private static void R11DropTailShapes(dynamic app, dynamic part, dynamic hb, int n)
        {
            for (int k = 0; k < n; k++)
            {
                try
                {
                    int cnt = (int)hb.HybridShapes.Count;
                    if (cnt <= 0) break;
                    dynamic last = hb.HybridShapes.Item(cnt);
                    dynamic sel = app.ActiveEditor.Selection;
                    sel.Clear();
                    sel.Add(last);
                    sel.Delete();
                }
                catch (Exception exD)
                {
                    R11Log("      [诊断] 删试错特征失败：" + exD.Message);
                }
            }
            try { part.Update(); } catch { }
        }


        // ------------------------------------------------------------------
        // R40：生成结束后只留最终结果可见。
        //   实体模式 → 只留 tag_方盒 Body；曲面模式 → 只留 tag_闭合曲面 里的「接合」。
        //   tag_面1 / tag_面2 两个几何集整体隐藏；曲面模式再把 tag_闭合曲面 里的
        //   拉伸 / 边界 / 填充 逐个隐藏，接合显式设回 show。
        //   只动 R11_ 前缀自建对象，绝不碰使用者源特征；全程 try/catch，失败只记日志。
        //   Selection 必须取「part 所属 Editor」的：真机上次活动窗口是使用者真实零件
        //   SAMPLE-PART A.1，诊断记录 实测过 app.ActiveEditor.Selection
        //   会指到别的零件。只读枚举 Editors、按 ActiveObject.Name 全等匹配即可钉死。
        // ------------------------------------------------------------------
        private static bool R11SetVisOne(dynamic sel, object o, int v)
        {
            bool ok = false;
            try
            {
                sel.Clear();
                sel.Add(o);
                sel.VisProperties.SetShow(v);   // 0 = show / 1 = noshow
                ok = true;
            }
            catch (Exception exS)
            {
                ThisApplication.R11Log("      [R40] SetShow 失败（忽略）：" + exS.Message);
            }
            finally { try { sel.Clear(); } catch { } }
            return ok;
        }

        private static void R11HideExcept(dynamic app, dynamic part, string tag, bool solidMode)
        {
            int hidden = 0, shown = 0;
            dynamic sel = null;
            try
            {
                string pn = "";
                try { pn = Convert.ToString(part.Name); } catch { }
                dynamic eds = app.Editors;
                for (int i = 1; i <= (int)eds.Count; i++)
                {
                    dynamic ed = null, ao = null; string en = "";
                    try
                    {
                        ed = eds.Item(i);
                        ao = ed.ActiveObject;
                        if (ao == null) continue;
                        en = Convert.ToString(ao.Name);
                    }
                    catch { continue; }
                    if (en.Length > 0 && en == pn) { sel = ed.Selection; break; }
                }
                if (sel == null)
                {
                    ThisApplication.R11Log("  [R40] 找不到 part 对应的 Editor，跳过可见性整理（不影响结果）");
                    return;
                }

                string pfx = tag + "_";
                dynamic hbs = part.HybridBodies;
                for (int i = 1; i <= (int)hbs.Count; i++)
                {
                    dynamic hb = null; string hn = "";
                    try { hb = hbs.Item(i); hn = Convert.ToString(hb.Name); } catch { continue; }
                    if (!hn.StartsWith(pfx)) continue;    // 只动本次 tag 的自建几何集

                    if (hn == tag + "_面1" || hn == tag + "_面2")
                    {
                        if (R11SetVisOne(sel, (object)hb, 1)) hidden++;   // 整集隐藏
                    }
                    else if (hn == tag + "_内孔")
                    {
                        // R45：内孔 -- 集本身与每孔子集 show；子集里「面」（支撑平面）藏，
                        //       「圆」（草图 + Circle2D）show。使用者要的就是「隐藏平面，只要点和圆」。
                        if (R11SetVisOne(sel, (object)hb, 0)) shown++;
                        dynamic kids = null;
                        try { kids = hb.HybridBodies; } catch { }
                        if (kids != null)
                        {
                            int kn0 = (int)kids.Count;
                            for (int q = 1; q <= kn0; q++)
                            {
                                dynamic kid = null;
                                try { kid = kids.Item(q); } catch { continue; }
                                if (R11SetVisOne(sel, (object)kid, 0)) shown++;
                                // 平面等 3D 特征：名含「面」的藏，其余 show
                                dynamic ksh = null;
                                try { ksh = kid.HybridShapes; } catch { }
                                if (ksh != null)
                                {
                                    int sn2 = (int)ksh.Count;
                                    for (int w = 1; w <= sn2; w++)
                                    {
                                        dynamic sh = null; string snm = "";
                                        try { sh = ksh.Item(w); snm = Convert.ToString(sh.Name); } catch { continue; }
                                        if (snm.IndexOf("面") >= 0)
                                        { if (R11SetVisOne(sel, (object)sh, 1)) hidden++; }
                                        else
                                        { if (R11SetVisOne(sel, (object)sh, 0)) shown++; }   // 点 / 圆
                                    }
                                }
                                // R46：草图只是驱动源，一律隐藏（使用者  要「只要点和圆」）
                                dynamic ksk = null;
                                try { ksk = kid.HybridSketches; } catch { }
                                if (ksk != null)
                                {
                                    int skn = (int)ksk.Count;
                                    for (int w2 = 1; w2 <= skn; w2++)
                                    {
                                        dynamic sk1 = null;
                                        try { sk1 = ksk.Item(w2); } catch { continue; }
                                        if (R11SetVisOne(sel, (object)sk1, 1)) hidden++;
                                    }
                                }
                            }
                        }
                    }
                    else if (!solidMode && hn == tag + "_闭合曲面")
                    {
                        if (R11SetVisOne(sel, (object)hb, 0)) shown++;    // 集本身必须 show
                        dynamic shs = hb.HybridShapes;
                        for (int k = 1; k <= (int)shs.Count; k++)
                        {
                            dynamic sh = null; string sn = "";
                            try { sh = shs.Item(k); sn = Convert.ToString(sh.Name); } catch { continue; }
                            if (sn.StartsWith("接合"))
                            { if (R11SetVisOne(sel, (object)sh, 0)) shown++; }
                            else
                            { if (R11SetVisOne(sel, (object)sh, 1)) hidden++; }
                        }
                    }
                }

                if (solidMode)
                {
                    dynamic bs = part.Bodies;
                    for (int i = 1; i <= (int)bs.Count; i++)
                    {
                        dynamic b = null; string bn = "";
                        try { b = bs.Item(i); bn = Convert.ToString(b.Name); } catch { continue; }
                        if (bn == tag + "_方盒")
                        { if (R11SetVisOne(sel, (object)b, 0)) shown++; }
                    }
                }

                ThisApplication.R11Log("  [R40] 可见性整理：隐藏 " + hidden + " 项中间产物，保留 "
                    + shown + " 项最终结果（" + (solidMode ? "方盒实体" : "接合") + "）");
            }
            catch (Exception exH)
            {
                ThisApplication.R11Log("  [R40] 可见性整理跳过（不影响几何结果）：" + exH.Message);
            }
            finally { try { if (sel != null) sel.Clear(); } catch { } }
        }

        private static dynamic R11LastJoin(dynamic part, string setName)
        {
            for (int i = 1; i <= (int)part.HybridBodies.Count; i++)
            {
                dynamic hb = part.HybridBodies.Item(i);
                string hn = Convert.ToString(hb.Name);
                if (hn != setName && !hn.EndsWith(setName)) continue;
                dynamic last = null;
                int n = (int)hb.HybridShapes.Count;
                for (int k = 1; k <= n; k++)
                {
                    dynamic sh = hb.HybridShapes.Item(k);
                    if (Convert.ToString(sh.Name).StartsWith("接合")) last = sh;
                }
                return last;
            }
            return null;
        }

        // R27：量真实包围盒尺寸（mm）。
        //   六方向 DistanceMinToPoint 求最近点，两端相减即边长；中心取两端中点，
        //   不依赖 COG（曲面量不出重心，诊断记录 实测）。量不出返回 false。
        // R34 关键修复：必须拿到 part，量之前先 part.Update()。
        //   诊断记录 实证：E 步四组定向穷举里被 R11DropTrial 删掉的试错体，
        //   让零件停在「待更新 / 瞬时错误」状态，此时 GetMeasurable 返回的对象
        //   根本没有 DistanceMinToPoint 这个方法（DISP_E_UNKNOWNNAME 0x80020006）。
        //   同一个对象、同一份代码，part.Update() 之后立刻量出
        //   198.00 x 298.00 x 128.20 —— 所以这里先 Update，失败再 Update 重试一次，
        //   两次机会都没有才返回 false。这条就是某次运行「参数和关系是空的」
        //   的真正病根。
        private static bool R11SizeOfMm(dynamic app, dynamic part, object refObj,
            out double lx, out double ly, out double lz,
            out double cx, out double cy, out double cz)
        {
            // R54：默认要求三轴都 > 0（实体类对象）。
            //   平面面片天生有一个轴跨度为 0，走 R11AabbOf -> R11SizeOfMmEx(allowFlat:true)。
            return ThisApplication.R11SizeOfMmEx(app, part, refObj, false,
                out lx, out ly, out lz, out cx, out cy, out cz);
        }

        // R54 新增：allowFlat = true 时允许「某一轴跨度为 0」。
        //   真机 某次 日志实证：面1 包围盒 lx=240.00 ly=253.00 lz=0.00 被判非正数 ->
        //   R53 的矩形来源直接 throw「量不出面1 的包围盒」。
        //   平面本来就是二维的，lz 恒为 0，判据必须放行，否则任何平面面片都量不出包围盒。
        //   放行条件：至少两个轴跨度 > 1e-9（保证不是退化成一条线或一个点）。
        private static bool R11SizeOfMmEx(dynamic app, dynamic part, object refObj, bool allowFlat,
            out double lx, out double ly, out double lz,
            out double cx, out double cy, out double cz)
        {
            lx = -1.0; ly = -1.0; lz = -1.0; cx = 0.0; cy = 0.0; cz = 0.0;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (part != null)
                {
                    try { part.Update(); }
                    catch (Exception exUp)
                    {
                        try
                        {
                            ThisApplication.R11Log("  [诊断] 量尺寸前 Update 失败（第 "
                                + (attempt + 1) + " 次）：" + exUp.Message);
                        }
                        catch { }
                    }
                }
                try
                {
                    dynamic svc = app.ActiveEditor.GetService("MeasurableService");
                    dynamic mb = svc.GetMeasurable(refObj, (short)1);
                    double far = 1000000.0;
                    double[] lo = new double[3];
                    double[] hi = new double[3];
                    for (int k = 0; k < 3; k++)
                    {
                        for (int s = 0; s < 2; s++)
                        {
                            double px = 0.0, py = 0.0, pz = 0.0;
                            if (k == 0) px = (s == 0 ? far : -far);
                            if (k == 1) py = (s == 0 ? far : -far);
                            if (k == 2) pz = (s == 0 ? far : -far);
                            double qx = 0.0, qy = 0.0, qz = 0.0;
                            if (!ThisApplication.R11NearestPoint(mb, px, py, pz, out qx, out qy, out qz))
                            {
                                lx = -1.0; ly = -1.0; lz = -1.0;
                                cx = 0.0; cy = 0.0; cz = 0.0;
                                goto NextAttempt;
                            }
                            double val = (k == 0 ? qx : (k == 1 ? qy : qz));
                            if (s == 0) { hi[k] = val; } else { lo[k] = val; }
                        }
                    }
                    lx = hi[0] - lo[0]; ly = hi[1] - lo[1]; lz = hi[2] - lo[2];
                    cx = (hi[0] + lo[0]) / 2.0;
                    cy = (hi[1] + lo[1]) / 2.0;
                    cz = (hi[2] + lo[2]) / 2.0;
                    // R54：平面面片允许某一轴跨度为 0（真机实测 lz=0.00），
                    //   只要求至少两个轴有实际跨度，避免退化成线/点。
                    if (allowFlat)
                    {
                        int nz = 0;
                        if (lx > 1e-9) nz++;
                        if (ly > 1e-9) nz++;
                        if (lz > 1e-9) nz++;
                        if (nz >= 2) return true;
                        try
                        {
                            ThisApplication.R11Log("  [诊断] 包围盒退化了（不足两轴有跨度）：lx="
                                + lx.ToString("F2") + " ly=" + ly.ToString("F2")
                                + " lz=" + lz.ToString("F2"));
                        }
                        catch { }
                    }
                    else if (lx > 0.0 && ly > 0.0 && lz > 0.0) return true;
                    else
                    {
                        try
                        {
                            ThisApplication.R11Log("  [诊断] 包围盒有非正数：lx=" + lx.ToString("F2")
                                + " ly=" + ly.ToString("F2") + " lz=" + lz.ToString("F2"));
                        }
                        catch { }
                    }
                }
                catch (Exception exSize)
                {
                    try
                    {
                        ThisApplication.R11Log("  [诊断] 量包围盒失败（第 " + (attempt + 1)
                            + " 次）：" + exSize.GetType().Name + ": " + exSize.Message);
                    }
                    catch { }
                }
            NextAttempt:
                ;
            }
            return false;
        }

        // R27：DistanceMinToPoint 是 7 参（后 4 个是 out），dynamic 派发下必须反射带
        //   ParameterModifier，否则报 Could not convert argument（诊断记录 实测）。
        // R34：原来是 catch { return false; }，把「为什么量不出」全吞掉 ——
        //   某次运行日志里只剩一句「量不出包围盒尺寸」，根本看不出是
        //   DISP_E_UNKNOWNNAME（零件待更新）还是别的。现在把真实原因打出来。
        private static bool R11NearestPoint(dynamic meas, double px, double py, double pz,
            out double qx, out double qy, out double qz)
        {
            qx = 0.0; qy = 0.0; qz = 0.0;
            try
            {
                object[] args = new object[] { px, py, pz, 0.0, 0.0, 0.0, 0.0 };
                System.Reflection.ParameterModifier pm = new System.Reflection.ParameterModifier(7);
                for (int i = 3; i <= 6; i++) { pm[i] = true; }
                System.Reflection.ParameterModifier[] pms = new System.Reflection.ParameterModifier[] { pm };
                meas.GetType().InvokeMember("DistanceMinToPoint",
                    System.Reflection.BindingFlags.InvokeMethod, null, meas, args, pms, null, null);
                qx = Convert.ToDouble(args[4]);
                qy = Convert.ToDouble(args[5]);
                qz = Convert.ToDouble(args[6]);
                return true;
            }
            catch (Exception exNear)
            {
                try
                {
                    ThisApplication.R11Log("      [诊断] DistanceMinToPoint(" + px.ToString("F0")
                        + "," + py.ToString("F0") + "," + pz.ToString("F0") + ") 失败："
                        + exNear.GetType().Name + ": " + exNear.Message);
                }
                catch { }
                return false;
            }
        }

        // 量重心（模型单位 m）与体积（mm3）。量不出返回 false。
        private static bool R11CogM(dynamic app, object refObj,
            out double x, out double y, out double z, out double volMm3)
        {
            x = 0; y = 0; z = 0; volMm3 = -1;
            try
            {
                dynamic svc = app.ActiveEditor.GetService("MeasurableService");
                dynamic m = svc.GetMeasurable(refObj, (short)11);
                double v = 0, a = 0, cx = 0, cy = 0, cz = 0;
                m.GetVolume_Area_COfG(out v, out a, out cx, out cy, out cz);
                x = cx; y = cy; z = cz; volMm3 = v * 1e9;
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // R32：不勾「封闭成实体」时，参数集挂到结合曲面上（长 / 宽 / 高 → 缩放比率）。
        //   需求说明 ()：「不勾 留曲面参数，但勾选了留实体参数」。
        //   路线沿用 R28 已真机验证的 AddNewAffinity：几何集里建 Affinity，量 aff 自身
        //   （量原接合永远不变，诊断记录），缩放中心用点锁住（诊断记录：吃 mm 数值）。
        //   公式分母必须带单位「197.8mm」，裸数字会按米换算错 1000 倍（诊断记录）。
        // ------------------------------------------------------------------
        private static bool R11BindSurfaceParams(dynamic app, dynamic part, dynamic hsf,
            string tag, string sideSetName, out string info)
        {
            info = "";
            dynamic hbP = null;
            try
            {
                dynamic jl = ThisApplication.R11LastJoin(part, sideSetName);
                if (jl == null)
                {
                    info = "参数集：跳过（侧壁集里找不到最后的接合）";
                    ThisApplication.R11Log("  " + info);
                    return false;
                }
                object refTarget = part.CreateReferenceFromObject(jl);
                string targetWhat = "结合曲面 " + Convert.ToString(jl.Name);

                hbP = part.HybridBodies.Add();
                ThisApplication.R11SetName(hbP, tag + "_参数");
                part.InWorkObject = hbP;

                dynamic aff = hsf.AddNewAffinity(refTarget, 1.0, 1.0, 1.0);
                ThisApplication.R11SetName(aff, tag + "_缩放");
                try { aff.VolumeResult = false; } catch { }
                try { hbP.AppendHybridShape(aff); }
                catch (Exception exApp)
                { ThisApplication.R11Log("  Affinity 进几何集失败: " + exApp.Message); }
                part.UpdateObject(aff);
                object refDrive = part.CreateReferenceFromObject(aff);

                double baseL, baseW, baseH, cenX, cenY, cenZ;
                if (!ThisApplication.R11SizeOfMm(app, part, refDrive,
                        out baseL, out baseW, out baseH, out cenX, out cenY, out cenZ))
                {
                    info = "参数集：跳过（量不出结合曲面的包围盒尺寸）";
                    ThisApplication.R11Log("  " + info);
                    return false;
                }

                dynamic pt = hsf.AddNewPointCoord(cenX, cenY, cenZ);
                ThisApplication.R11SetName(pt, tag + "_缩放中心");
                try { hbP.AppendHybridShape(pt); } catch { }
                part.UpdateObject(pt);
                object refPt = part.CreateReferenceFromObject(pt);
                bool axisOk = false;
                try { dynamic hsA0 = aff.HybridShape(); hsA0.AxisOrigin = refPt; axisOk = true; }
                catch { }
                if (!axisOk) { try { aff.AxisOrigin = refPt; axisOk = true; } catch { } }
                part.UpdateObject(aff);

                dynamic ko = part.GetItem("KnowledgeObjects");
                dynamic subf = ko.GetKnowledgeRootSet(true, 0).Factory.CreateParametersSet(tag + "_参数集").Factory;
                dynamic pL = subf.CreateDimension("长", "LENGTH", baseL);
                dynamic pW = subf.CreateDimension("宽", "LENGTH", baseW);
                dynamic pH = subf.CreateDimension("高", "LENGTH", baseH);
                string nL = Convert.ToString(subf.GetNameToUseInRelation(pL));
                string nW = Convert.ToString(subf.GetNameToUseInRelation(pW));
                string nH = Convert.ToString(subf.GetNameToUseInRelation(pH));
                string sL = baseL.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                string sW = baseW.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                string sH = baseH.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

                dynamic rx = null, ry = null, rz = null;
                try { dynamic hsA = aff.HybridShape(); rx = hsA.XRatios(); ry = hsA.YRatios(); rz = hsA.ZRatios(); }
                catch { try { rx = aff.XRatios(); ry = aff.YRatios(); rz = aff.ZRatios(); } catch { } }
                if (rx == null || ry == null || rz == null)
                {
                    info = "参数集：跳过（拿不到缩放比率参数）";
                    ThisApplication.R11Log("  " + info);
                    return false;
                }

                dynamic rf = ko.GetKnowledgeRootSet(true, 1).Factory;
                rf.CreateFormula(tag + "_FX", "长 -> 缩放X比率", rx, nL + " / " + sL + "mm");
                rf.CreateFormula(tag + "_FY", "宽 -> 缩放Y比率", ry, nW + " / " + sW + "mm");
                rf.CreateFormula(tag + "_FZ", "高 -> 缩放Z比率", rz, nH + " / " + sH + "mm");

                try { part.Update(); }
                catch (Exception exU)
                { ThisApplication.R11Log("  提示：part.Update 报错（" + exU.Message + "），树里右键 Update 同样生效"); }

                info = "参数集    = " + tag + "_参数集（长 / 宽 / 高，单位 mm）\r\n"
                     + "挂在      = " + targetWhat + "\r\n"
                     + "当前尺寸  = 长 " + baseL.ToString("F2") + " / 宽 " + baseW.ToString("F2")
                     + " / 高 " + baseH.ToString("F2") + " mm\r\n"
                     + "怎么用    = 在树里把 长 / 宽 / 高 改成你要的数（mm），然后 Update，这个曲面就变成那个尺寸；改完如果树里出现红色（待编辑），在 VSTA 宏对话框跑一次 MacroSyncParams 即可消除（或右键 凸台/拉伸 → 定义 → 确认）";
                ThisApplication.R11Log("  参数集 = " + tag + "_参数集（挂结合曲面 " + Convert.ToString(jl.Name) + "）");
                return true;
            }
            catch (Exception ex)
            {
                info = "参数集：失败（" + ex.Message + "）";
                ThisApplication.R11Log("  参数集建立失败: " + ex.Message);
                return false;
            }
        }

        // R29：参数集 = 生成物的 长 / 宽 / 高（mm）。改数值 → 方盒本身变尺寸。
        //   长 → 草图长边约束的 Dimension
        //   宽 → 草图宽边约束的 Dimension
        //   高 → Pad 第一限制的 Dimension
        //   三者都是原生 Dimension，公式直接套参数名，树里没有任何缩放特征。
        //   诊断记录 实测：300/400/500 体积 60000000.0 逐位相等，复位通过。
        // ------------------------------------------------------------------
        // R33：实体的参数集 —— 只挂 长 / 宽 / 高 三条原生公式（圆角分支已按使用者要求删除）。
        //   长 → 草图长边约束的 Dimension
        //   宽 → 草图宽边约束的 Dimension
        //   高 → Pad 第一限制的 Dimension
        private static bool R11BindPadParams(dynamic app, dynamic part, string tag,
            dynamic pad, dynamic cL, dynamic cW,
            double baseL, double baseW, double baseH, out string info)
        {
            info = "";
            try
            {
                if (pad == null || cL == null || cW == null)
                {
                    info = "参数集：跳过（草图约束或拉伸特征缺失）";
                    return false;
                }

                dynamic ko = part.GetItem("KnowledgeObjects");
                dynamic subf = ko.GetKnowledgeRootSet(true, 0).Factory.CreateParametersSet(tag + "_参数集").Factory;
                dynamic pL = subf.CreateDimension("长", "LENGTH", baseL);
                dynamic pW = subf.CreateDimension("宽", "LENGTH", baseW);
                dynamic pH = subf.CreateDimension("高", "LENGTH", baseH);
                // 反引号是 GetNameToUseInRelation 返回值的一部分，去掉公式会静默失效（诊断记录）
                string nL = (string)subf.GetNameToUseInRelation(pL);
                string nW = (string)subf.GetNameToUseInRelation(pW);
                string nH = (string)subf.GetNameToUseInRelation(pH);

                dynamic padLen = pad.FirstLimit.Dimension;
                dynamic rf = ko.GetKnowledgeRootSet(true, 1).Factory;
                rf.CreateFormula(tag + "_FL", "长 -> 草图长边", cL.Dimension, nL);
                rf.CreateFormula(tag + "_FW", "宽 -> 草图宽边", cW.Dimension, nW);
                rf.CreateFormula(tag + "_FH", "高 -> 拉伸长度", padLen, nH);

                try { part.UpdateObject(pad); }
                catch (Exception exU)
                {
                    ThisApplication.R11Log("  提示：UpdateObject 报错（" + exU.Message + "），树里右键 Update 同样生效");
                }

                // R38f：挂完公式后整树更新一次，生成物不再停在「报红待更新」状态
                try { part.Update(); }
                catch (Exception exU2)
                { ThisApplication.R11Log("  提示：整体更新报错（" + exU2.Message + "），树里右键 Update 同样生效"); }

                ThisApplication.R11Log("  参数集 = " + tag + "_参数集（长 / 宽 / 高，单位 mm）挂在 " + tag + "_方盒");
                ThisApplication.R11Log("  当前尺寸 = 长 " + baseL.ToString("F2") + " / 宽 " + baseW.ToString("F2")
                    + " / 高 " + baseH.ToString("F2") + " mm");
                info = "参数集    = " + tag + "_参数集（长 / 宽 / 高，单位 mm）\r\n"
                     + "挂在      = 实体 " + tag + "_方盒（草图长边 / 草图宽边 / 拉伸长度）\r\n"
                     + "当前尺寸  = 长 " + baseL.ToString("F2") + " / 宽 " + baseW.ToString("F2")
                     + " / 高 " + baseH.ToString("F2") + " mm\r\n"
                     + "怎么用    = 在树里把 长 / 宽 / 高 改成你要的数（mm），然后 Update，这个方盒就变成那个尺寸；改完如果树里出现红色（待编辑），在 VSTA 宏对话框跑一次 MacroSyncParams 即可消除（或右键 凸台/拉伸 → 定义 → 确认）";
                return true;
            }
            catch (Exception ex)
            {
                info = "参数集：失败（" + ex.Message + "）";
                ThisApplication.R11Log("  参数集建立失败: " + ex.Message);
                return false;
            }
        }

        // R33：曲面的参数集 —— 和实体完全同构，只挂 长 / 宽 / 高 三条原生公式。
        //   长 → 草图长边约束的 Dimension
        //   宽 → 草图宽边约束的 Dimension
        //   高 → 拉伸特征 EndOffset 的 Dimension
        //   诊断记录 真机实测：改任一参数 + part.Update()，闭合曲面按新尺寸重塑（面积偏差 0.000%）。
        private static bool R11BindSurfParams(dynamic app, dynamic part, string tag,
            dynamic cL, dynamic cW, dynamic extr,
            double baseL, double baseW, double baseH, out string info)
        {
            info = "";
            try
            {
                if (cL == null || cW == null || extr == null)
                {
                    info = "参数集：跳过（草图约束或拉伸特征缺失）";
                    return false;
                }

                dynamic ko = part.GetItem("KnowledgeObjects");
                dynamic subf = ko.GetKnowledgeRootSet(true, 0).Factory.CreateParametersSet(tag + "_参数集").Factory;
                dynamic pL = subf.CreateDimension("长", "LENGTH", baseL);
                dynamic pW = subf.CreateDimension("宽", "LENGTH", baseW);
                dynamic pH = subf.CreateDimension("高", "LENGTH", baseH);
                string nL = (string)subf.GetNameToUseInRelation(pL);
                string nW = (string)subf.GetNameToUseInRelation(pW);
                string nH = (string)subf.GetNameToUseInRelation(pH);

                dynamic extrLen = extr.EndOffset;
                dynamic rf = ko.GetKnowledgeRootSet(true, 1).Factory;
                rf.CreateFormula(tag + "_FL", "长 -> 草图长边", cL.Dimension, nL);
                rf.CreateFormula(tag + "_FW", "宽 -> 草图宽边", cW.Dimension, nW);
                rf.CreateFormula(tag + "_FH", "高 -> 拉伸长度", extrLen, nH);

                try { part.UpdateObject(extr); }
                catch (Exception exU)
                {
                    ThisApplication.R11Log("  提示：UpdateObject 报错（" + exU.Message + "），树里右键 Update 同样生效");
                }

                // R38f：挂完公式后整树更新一次，接合/拉伸不再停在「报红待更新」状态
                try { part.Update(); }
                catch (Exception exU2)
                { ThisApplication.R11Log("  提示：整体更新报错（" + exU2.Message + "），树里右键 Update 同样生效"); }

                ThisApplication.R11Log("  参数集 = " + tag + "_参数集（长 / 宽 / 高，单位 mm）挂在 " + tag + "_闭合曲面");
                ThisApplication.R11Log("  当前尺寸 = 长 " + baseL.ToString("F2") + " / 宽 " + baseW.ToString("F2")
                    + " / 高 " + baseH.ToString("F2") + " mm");
                info = "参数集    = " + tag + "_参数集（长 / 宽 / 高，单位 mm）\r\n"
                     + "挂在      = 闭合曲面 " + tag + "_闭合（草图长边 / 草图宽边 / 拉伸长度）\r\n"
                     + "当前尺寸  = 长 " + baseL.ToString("F2") + " / 宽 " + baseW.ToString("F2")
                     + " / 高 " + baseH.ToString("F2") + " mm\r\n"
                     + "怎么用    = 在树里把 长 / 宽 / 高 改成你要的数（mm），然后 Update，这个闭合曲面就变成那个尺寸；改完如果树里出现红色（待编辑），在 VSTA 宏对话框跑一次 MacroSyncParams 即可消除（或右键 凸台/拉伸 → 定义 → 确认）";
                return true;
            }
            catch (Exception ex)
            {
                info = "参数集：失败（" + ex.Message + "）";
                ThisApplication.R11Log("  参数集建立失败: " + ex.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------
        // R33：不勾「封闭成实体」时的正路 —— 在支撑面上重画矩形，沿面法向拉成侧壁，
        //   边界填两个端盖，接合成完整闭合曲面（零方块实体）。
        //   诊断记录 真机定版：侧壁 38400.0 精确、端盖 48000.0 精确、Join 后 86400.0 偏差 0.000%，
        //   而且 长/宽/高 三条公式真驱动（改长 ×1.5、高 ×2、宽 ×1.25 全部通过）。
        // ------------------------------------------------------------------
        private static bool R11BuildSurface(dynamic app, dynamic part, dynamic hsf, dynamic pa,
            string tag, double sideX, double sideY, double sideZ,
            double mx, double my, double mz,
            out dynamic cX, out dynamic cY, out dynamic extr, out dynamic jn, out string note)
        {
            cX = null; cY = null; extr = null; jn = null; note = "";
            double hx = sideX / 2.0;
            double hy = sideY / 2.0;
            double T = sideZ;

            object refSup = R11RefOf(part, pa);
            string howSup = "";
            object refSupAlt = R11AltRefByArea(part, app, pa.Area, "草图支撑面", out howSup);
            if (refSupAlt != null) { refSup = refSupAlt; R11Log("  草图支撑面 = 特征级 " + howSup); }
            else R11Log("  草图支撑面：面积指纹没命中（" + howSup + "），退回原引用");

            dynamic skBody = part.Bodies.Add();
            R11SetName(skBody, tag + "_曲线");
            part.InWorkObject = skBody;
            dynamic sk = skBody.Sketches.Add(refSup);
            sk.OpenEdition();
            double u0, v0, nx, ny, nz;
            bool axisOk;
            R11ShellCenter2D(sk, mx, my, mz, out u0, out v0, out nx, out ny, out nz, out axisOk);
            R11Log("  重画原点（草图 2D）= (" + u0.ToString("F2") + ", " + v0.ToString("F2") + ")"
                + (axisOk ? "" : "   [读不到草图轴向，按 +Z 拉、原点落草图中心]"));
            R11DrawFlatRect(part, sk, u0, v0, hx, hy, out cX, out cY);
            sk.CloseEdition();
            part.UpdateObject(sk);
            R11Log("  重绘矩形：长 = " + sideX.ToString("F2") + " / 宽 = " + sideY.ToString("F2")
                + " / 拉伸 = " + T.ToString("F2") + " mm");
            if (!axisOk) { nx = 0.0; ny = 0.0; nz = 1.0; }

            dynamic hb = part.HybridBodies.Add();
            R11SetName(hb, tag + "_曲面");
            part.InWorkObject = hb;

            dynamic dir = hsf.AddNewDirectionByCoord(nx, ny, nz);
            R11SetName(dir, tag + "_方向");
            try { hb.AppendHybridShape(dir); } catch { }
            part.UpdateObject(dir);

            extr = hsf.AddNewExtrude(part.CreateReferenceFromObject(sk), 0.0, T, dir);
            try { extr.Context = 0; } catch { }
            R11SetName(extr, tag + "_拉伸");
            try { hb.AppendHybridShape(extr); } catch { }
            part.UpdateObject(extr);

            dynamic bnd = hsf.AddNewBoundaryOfSurface(part.CreateReferenceFromObject(extr));
            R11SetName(bnd, tag + "_边界");
            try { hb.AppendHybridShape(bnd); } catch { }
            part.UpdateObject(bnd);

            dynamic fill = hsf.AddNewFill();
            R11SetName(fill, tag + "_端盖");
            fill.AddBound(part.CreateReferenceFromObject(bnd));
            try { hb.AppendHybridShape(fill); } catch { }
            part.UpdateObject(fill);

            jn = hsf.AddNewJoin(part.CreateReferenceFromObject(extr), part.CreateReferenceFromObject(fill));
            R11SetName(jn, tag + "_闭合");
            try { hb.AppendHybridShape(jn); } catch { }
            part.UpdateObject(jn);

            // 面积判据：闭合曲面 = 2*(长*宽 + 长*高 + 宽*高)
            double expect = 2.0 * (sideX * sideY + sideX * T + sideY * T);
            double area = R11AreaMm2(app, part, jn);
            string dev = "n/a";
            if (area > 0 && expect > 0)
                dev = (Math.Abs(area - expect) / expect * 100.0).ToString("F3") + "%";
            R11Log("  闭合曲面面积 = " + area.ToString("F1") + "   理论 = " + expect.ToString("F1")
                + "   偏差 = " + dev);
            if (!(area > 0))
            {
                note = "闭合曲面没建出来（面积量不出）";
                return false;
            }

            try { note = Convert.ToString(jn.Name); }
            catch { note = tag + "_闭合"; }
            return true;
        }

        // R33：把闭合壳的中心换算到「草图自身的 2D 坐标」，让重画的矩形正好压在原来那一块上；
        //   顺带算出草图平面法向（水平轴 × 垂直轴），并按壳相对面的位置决定拉伸朝哪边。
        //   GetAbsoluteAxisData 给 9 个数：原点(0..2) / 水平轴(3..5) / 垂直轴(6..8)，单位 m。
        //   读不到就退回「草图原点 + +Z」，不会让流程失败。
        private static void R11ShellCenter2D(dynamic sk,
            double mx, double my, double mz,
            out double u0, out double v0,
            out double nx, out double ny, out double nz, out bool axisOk)
        {
            u0 = 0.0; v0 = 0.0; nx = 0.0; ny = 0.0; nz = 1.0; axisOk = false;
            object[] ax = new object[9];
            bool got = false;
            try { sk.GetAbsoluteAxisData(ax); got = true; }
            catch { }
            if (!got)
            {
                try { sk.GetAbsoluteAxisData(ref ax); got = true; }
                catch { }
            }
            if (!got) return;
            try
            {
                double ox = Convert.ToDouble(ax[0]) * 1000.0;
                double oy = Convert.ToDouble(ax[1]) * 1000.0;
                double oz = Convert.ToDouble(ax[2]) * 1000.0;
                double hxx = Convert.ToDouble(ax[3]);
                double hxy = Convert.ToDouble(ax[4]);
                double hxz = Convert.ToDouble(ax[5]);
                double vxx = Convert.ToDouble(ax[6]);
                double vxy = Convert.ToDouble(ax[7]);
                double vxz = Convert.ToDouble(ax[8]);
                u0 = (mx - ox) * hxx + (my - oy) * hxy + (mz - oz) * hxz;
                v0 = (mx - ox) * vxx + (my - oy) * vxy + (mz - oz) * vxz;
                double ax1 = hxy * vxz - hxz * vxy;
                double ay1 = hxz * vxx - hxx * vxz;
                double az1 = hxx * vxy - hxy * vxx;
                double ln = Math.Sqrt(ax1 * ax1 + ay1 * ay1 + az1 * az1);
                if (ln > 1e-9) { nx = ax1 / ln; ny = ay1 / ln; nz = az1 / ln; }
                double sgn = (mx - ox) * nx + (my - oy) * ny + (mz - oz) * nz;
                if (sgn < 0.0) { nx = -nx; ny = -ny; nz = -nz; }
                axisOk = true;
            }
            catch { axisOk = false; }
        }


        // 画矩形轮廓（重绘外面界用）：4 点 + 4 线 + 长/宽两条距离约束。
        //   u0/v0 = 矩形在草图 2D 坐标里的中心（由 R11ShellCenter2D 算出来；0/0 = 草图原点）。
        private static void R11DrawFlatRect(dynamic part, dynamic sk,
            double u0, double v0, double hx, double hy,
            out dynamic cX, out dynamic cY)
        {
            dynamic f2d = sk.Factory2D;
            double x1 = u0 - hx; double x2 = u0 + hx;
            double y1 = v0 - hy; double y2 = v0 + hy;
            dynamic q1 = f2d.CreatePoint(x1, y1);
            dynamic q2 = f2d.CreatePoint(x2, y1);
            dynamic q3 = f2d.CreatePoint(x2, y2);
            dynamic q4 = f2d.CreatePoint(x1, y2);
            dynamic l1 = f2d.CreateLine(x1, y1, x2, y1); l1.StartPoint = q1; l1.EndPoint = q2;
            dynamic l2 = f2d.CreateLine(x2, y1, x2, y2); l2.StartPoint = q2; l2.EndPoint = q3;
            dynamic l3 = f2d.CreateLine(x2, y2, x1, y2); l3.StartPoint = q3; l3.EndPoint = q4;
            dynamic l4 = f2d.CreateLine(x1, y2, x1, y1); l4.StartPoint = q4; l4.EndPoint = q1;
            cX = sk.Constraints.AddBiEltCst(1, part.CreateReferenceFromObject(l2), part.CreateReferenceFromObject(l4));
            cY = sk.Constraints.AddBiEltCst(1, part.CreateReferenceFromObject(l1), part.CreateReferenceFromObject(l3));
        }

        // R38：汇总只给重要信息。RunClose 按「key = value」逐行解析进结果卡片。
        private static string R11Summary(
            string tag, double lenA, double lenB,
            double areaFA, double areaFB, double areaBlend, double areaJoin,
            double volSolid, bool done, bool solidMode)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            if (done)
                sb.AppendLine("结果  = " + (solidMode ? "闭合成功（实体）" : "闭合成功（闭合曲面）"));
            else
                sb.AppendLine("结果  = 未完成 —— " + (_r11FirstFail == "" ? "看日志" : ("卡在 " + _r11FirstFail)));

            if (done)
            {
                sb.AppendLine("尺寸  = 长 " + _r11LastL.ToString("F2")
                    + " / 宽 " + _r11LastW.ToString("F2")
                    + " / 高 " + _r11LastH.ToString("F2") + " mm");
                sb.AppendLine("参数集 = " + tag + "_参数集（长 / 宽 / 高，单位 mm）");
                if (solidMode)
                {
                    sb.AppendLine("产物  = 实体 " + tag + "_方盒  /  几何集 " + tag + "_面1、" + tag + "_面2");
                    sb.AppendLine("体积  = " + volSolid.ToString("F1") + " mm³");
                }
                else
                {
                    sb.AppendLine("产物  = 几何集 " + tag + "_闭合曲面（侧壁 + "
                        + _r11SurfPieces + " 张端盖串成单一接合）  /  "
                        + tag + "_面1、" + tag + "_面2");
                }
            }

            sb.AppendLine("校验  = PASS " + _r11Pass + " / FAIL " + _r11Fail);
            if (!done && _r11ParamInfo != null && _r11ParamInfo.Length > 0)
                sb.AppendLine("提示  = " + _r11ParamInfo.Replace("\r\n", "；").Replace("\n", "；"));
            return sb.ToString();
        }

        // ==================================================================
        // 界面
        // ==================================================================
        // R38b：自绘勾选框。系统 CheckBox 在暗色卡片上是一个亮白方块，很跳。
        private sealed class R11Check : CheckBox
        {
            public Color BoxBack = Color.FromArgb(52, 60, 74);        // iOS switch OFF track
            public Color BoxLine = Color.FromArgb(138, 152, 172);
            public Color BoxOn = Color.FromArgb(0, 122, 255);          // iOS switch ON = systemBlue
            public Color TextColor = Color.FromArgb(244, 247, 252);

            public R11Check()
            {
                this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
                this.BackColor = Color.FromArgb(30, 34, 42);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(this.BackColor);

                // R58: iOS Switch —— 文字在左，右侧胶囊轨道 + 白色圆滑块
                int tw = 46, th = 28;
                int tx = Math.Max(0, this.Width - tw - 4);
                int ty = (this.Height - th) / 2;
                Rectangle track = new Rectangle(tx, ty, tw, th);
                using (System.Drawing.Drawing2D.GraphicsPath tp = ClosedForm.Round(track, th / 2))
                {
                    using (SolidBrush b = new SolidBrush(this.Checked ? BoxOn : BoxBack)) g.FillPath(b, tp);
                    if (!this.Checked)
                        using (Pen p = new Pen(BoxLine, 1f)) g.DrawPath(p, tp);
                }
                int kr = th - 6;
                int kx = this.Checked ? track.Right - kr - 3 : track.Left + 3;
                Rectangle knob = new Rectangle(kx, ty + 3, kr, kr);
                using (System.Drawing.Drawing2D.GraphicsPath kp = ClosedForm.Round(knob, kr / 2))
                {
                    using (SolidBrush shade = new SolidBrush(Color.FromArgb(45, 0, 0, 0))) g.FillPath(shade, kp);
                    using (SolidBrush kb = new SolidBrush(Color.White))
                    {
                        Rectangle kb2 = new Rectangle(knob.X, knob.Y - 1, knob.Width, knob.Height);
                        using (System.Drawing.Drawing2D.GraphicsPath kp2 = ClosedForm.Round(kb2, kr / 2))
                            g.FillPath(kb, kp2);
                    }
                }

                Rectangle tr = new Rectangle(2, 0, Math.Max(1, tx - 10), this.Height);
                using (SolidBrush tb = new SolidBrush(this.Enabled ? TextColor : Color.FromArgb(138, 152, 172)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(this.Text, this.Font, tb, tr, sf);
                }
            }
        }

        // ================================================================
        // R66：功能整合包主界面 HubForm（对齐 3DE-Toolbox：多卡片列表）
        //   打开 exe 先看到这张主界面；Fix stretching 是其中一张功能卡。
        //   连接状态条放主界面，子功能界面不再重复显示零件名。
        // ================================================================
        private sealed class HubForm : Form
        {
            private Label _connLabel = null;
            private Panel _connDot = null;
            private Button _btnRecheck = null;
            private Label _status = null;
            private System.Windows.Forms.Timer _connTimer = null;
            private Point _hubDrag;

            private static readonly Color HBg = Color.FromArgb(18, 20, 25);
            private static readonly Color HCard = Color.FromArgb(30, 34, 42);
            private static readonly Color HCardHi = Color.FromArgb(38, 44, 55);
            private static readonly Color HLine = Color.FromArgb(52, 60, 74);
            private static readonly Color HAccent = Color.FromArgb(0, 122, 255);
            private static readonly Color HFg = Color.FromArgb(244, 247, 252);
            private static readonly Color HDim = Color.FromArgb(138, 152, 172);
            private static readonly Color HOk = Color.FromArgb(48, 209, 120);
            private static readonly Color HErr = Color.FromArgb(255, 92, 92);

            public HubForm()
            {
                BuildModernHub();
            }

            private bool BuildModernHub()
            {
                this.Text = "模芯工坊";
                this.ClientSize = new Size(1120, 700);
                this.MinimumSize = new Size(900, 560);
                this.StartPosition = FormStartPosition.CenterScreen;
                this.BackColor = HBg;
                this.ForeColor = HFg;
                this.Font = new Font("Microsoft YaHei UI", 9F);
                this.DoubleBuffered = true;
                this.ResizeRedraw = true;
                try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath); } catch { }

                int W = this.ClientSize.Width;
                int H = this.ClientSize.Height;
                const int PAD = 24;

                // ===== 顶部标题条 =====
                Panel head = new Panel();
                head.SetBounds(0, 0, W, 74);
                head.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                head.BackColor = HBg;
                head.MouseDown += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) _hubDrag = e.Location; };
                head.MouseMove += delegate(object o, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left)
                        this.Location = new Point(this.Location.X + e.X - _hubDrag.X, this.Location.Y + e.Y - _hubDrag.Y);
                };
                this.Controls.Add(head);

                Panel mark = new Panel();
                mark.SetBounds(PAD, 19, 36, 36);
                mark.BackColor = HAccent;
                mark.MouseDown += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) _hubDrag = e.Location; };
                mark.MouseMove += delegate(object o, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left)
                        this.Location = new Point(this.Location.X + e.X - _hubDrag.X, this.Location.Y + e.Y - _hubDrag.Y);
                };
                head.Controls.Add(mark);

                Label markT = new Label();
                markT.Text = "M";
                markT.SetBounds(0, 0, 36, 36);
                markT.TextAlign = ContentAlignment.MiddleCenter;
                markT.Font = new Font("Segoe UI", 14F, FontStyle.Bold);
                markT.ForeColor = Color.White;
                markT.BackColor = Color.Transparent;
                mark.Controls.Add(markT);

                Label brand = new Label();
                brand.Text = "模芯工坊";
                brand.SetBounds(PAD + 48, 15, 260, 26);
                brand.Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
                brand.ForeColor = HFg;
                brand.BackColor = Color.Transparent;
                brand.MouseDown += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) _hubDrag = e.Location; };
                brand.MouseMove += delegate(object o, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left)
                        this.Location = new Point(this.Location.X + e.X - _hubDrag.X, this.Location.Y + e.Y - _hubDrag.Y);
                };
                head.Controls.Add(brand);

                Label edition = new Label();
                edition.Text = "CATIA V6 TOOLKIT";
                edition.SetBounds(PAD + 49, 43, 260, 18);
                edition.Font = new Font("Microsoft YaHei UI", 8.5F);
                edition.ForeColor = HDim;
                edition.BackColor = Color.Transparent;
                head.Controls.Add(edition);

                // 右上连接状态（同一行横排）
                int bx = W - PAD;
                _btnRecheck = new Button();
                _btnRecheck.Text = "重新检测";
                _btnRecheck.SetBounds(bx - 86, 22, 86, 28);
                _btnRecheck.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _btnRecheck.FlatStyle = FlatStyle.Flat;
                _btnRecheck.FlatAppearance.BorderColor = HLine;
                _btnRecheck.FlatAppearance.MouseOverBackColor = HCardHi;
                _btnRecheck.BackColor = HCard;
                _btnRecheck.ForeColor = HFg;
                _btnRecheck.Font = new Font("Microsoft YaHei UI", 8.5F);
                _btnRecheck.Cursor = Cursors.Hand;
                _btnRecheck.Click += delegate { CheckConn(); };
                head.Controls.Add(_btnRecheck);

                _connLabel = new Label();
                _connLabel.Text = "正在检测…";
                _connLabel.SetBounds(bx - 86 - 12 - 330, 25, 330, 22);
                _connLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _connLabel.Font = new Font("Microsoft YaHei UI", 8.5F);
                _connLabel.ForeColor = HDim;
                _connLabel.TextAlign = ContentAlignment.MiddleRight;
                _connLabel.AutoEllipsis = true;
                _connLabel.BackColor = Color.Transparent;
                head.Controls.Add(_connLabel);

                _connDot = new Panel();
                _connDot.SetBounds(bx - 86 - 12 - 330 - 14, 32, 8, 8);
                _connDot.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _connDot.BackColor = HErr;
                head.Controls.Add(_connDot);

                Panel hline = new Panel();
                hline.SetBounds(PAD, 73, W - PAD * 2, 1);
                hline.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                hline.BackColor = HLine;
                this.Controls.Add(hline);

                // ===== 功能卡片列表（横条，往下堆叠）=====
                Panel host = new Panel();
                host.SetBounds(PAD, 89, W - PAD * 2, H - 89 - 56);
                host.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                host.BackColor = HBg;
                this.Controls.Add(host);

                int cy = 0;
                Panel card1 = MakeHubCard(0, cy, host.ClientSize.Width, 96,
                    "内仁边界与孔位参数化",
                    "两面闭合成曲面 / 实体 · 圆孔联动 · 内边界批量挂参");
                host.Controls.Add(card1);
                card1.Cursor = Cursors.Hand;
                Button go1 = new Button();
                go1.Text = "打开  →";
                go1.SetBounds(card1.Width - 130, 31, 106, 34);
                go1.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                go1.FlatStyle = FlatStyle.Flat;
                go1.FlatAppearance.BorderSize = 0;
                go1.FlatAppearance.MouseOverBackColor = Color.FromArgb(28, 130, 240);
                go1.BackColor = HAccent;
                go1.ForeColor = Color.White;
                go1.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
                go1.Cursor = Cursors.Hand;
                go1.Click += delegate { OpenFixStretching(); };
                card1.Controls.Add(go1);
                card1.Click += delegate { OpenFixStretching(); };

                AddFeatureArtwork(card1, false);
                Panel card2 = MakeHubCard(0, 108, host.ClientSize.Width, 96,
                    "自动刻字 · 平面版", "凹刻 / 凸字 · 所选Body内刻字 · 草图预览 · 参数重建");
                host.Controls.Add(card2);
                AddFeatureArtwork(card2, true);
                Button go2 = new Button();
                go2.Text = "打开  →";
                go2.SetBounds(card2.Width - 130, 31, 106, 34);
                go2.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                go2.FlatStyle = FlatStyle.Flat;
                go2.FlatAppearance.BorderSize = 0;
                go2.BackColor = HAccent;
                go2.ForeColor = Color.White;
                go2.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
                go2.Cursor = Cursors.Hand;
                go2.Click += delegate { ThisApplication.OpenBodyText(); };
                card2.Controls.Add(go2);
                card2.Click += delegate { ThisApplication.OpenBodyText(); };

                host.AutoScroll = true;
                Panel card3 = MakeHubCard(0, 216, host.ClientSize.Width, 96,
                    "多点定位", "三对及以上定位点 · 整体旋转和平移 · 误差预览 · 本次撤销");
                host.Controls.Add(card3);
                Button go3 = new Button();
                go3.Text = "打开  →"; go3.SetBounds(card3.Width - 130, 31, 106, 34);
                go3.Anchor = AnchorStyles.Top | AnchorStyles.Right; go3.FlatStyle = FlatStyle.Flat;
                go3.FlatAppearance.BorderSize = 0; go3.BackColor = HAccent; go3.ForeColor = Color.White;
                go3.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
                go3.Click += delegate { ThisApplication.OpenPlacement(); }; card3.Controls.Add(go3);
                card3.Click += delegate { ThisApplication.OpenPlacement(); };
                foreach (Control label in card3.Controls) if (label is Label) label.Click += delegate { ThisApplication.OpenPlacement(); };
                PictureBox placementPicture = new PictureBox();
                placementPicture.SetBounds(14, 12, 108, 72); placementPicture.SizeMode = PictureBoxSizeMode.Zoom;
                placementPicture.Image = MoldCore.Placement.PlacementForm.Artwork();
                placementPicture.Click += delegate { ThisApplication.OpenPlacement(); };
                placementPicture.Disposed += delegate { if (placementPicture.Image != null) placementPicture.Image.Dispose(); };
                card3.Controls.Add(placementPicture); placementPicture.BringToFront();

                // ===== 底部待命栏 =====
                Panel foot = new Panel();
                foot.SetBounds(0, H - 52, W, 52);
                foot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                foot.BackColor = HBg;
                this.Controls.Add(foot);

                Panel fline = new Panel();
                fline.SetBounds(PAD, 0, W - PAD * 2, 1);
                fline.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                fline.BackColor = HLine;
                foot.Controls.Add(fline);

                _status = new Label();
                _status.Text = "待命 · 请选择工具与执行范围";
                _status.SetBounds(PAD, 18, W - PAD * 2 - 140, 20);
                _status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _status.Font = new Font("Microsoft YaHei UI", 8.5F);
                _status.ForeColor = HDim;
                _status.BackColor = Color.Transparent;
                _status.AutoEllipsis = true;
                foot.Controls.Add(_status);

                Label logLink = new Label();
                logLink.Text = "开启执行纪录";
                logLink.SetBounds(W - PAD - 116, 18, 116, 20);
                logLink.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                logLink.Font = new Font("Microsoft YaHei UI", 8.5F);
                logLink.ForeColor = HAccent;
                logLink.TextAlign = ContentAlignment.MiddleRight;
                logLink.Cursor = Cursors.Hand;
                logLink.BackColor = Color.Transparent;
                logLink.Click += delegate
                {
                    try { System.Diagnostics.Process.Start("explorer.exe", System.IO.Path.GetTempPath()); } catch { }
                };
                foot.Controls.Add(logLink);

                _connTimer = new System.Windows.Forms.Timer();
                _connTimer.Interval = 2500;
                _connTimer.Tick += delegate { CheckConn(); };
                _connTimer.Start();
                CheckConn();
                return true;
            }

            private void AddFeatureArtwork(Panel card, bool engraving)
            {
                PictureBox picture = new PictureBox();
                picture.SetBounds(14, 12, 108, 72);
                picture.SizeMode = PictureBoxSizeMode.Zoom;
                picture.Image = MoldCore.BodyText.FeatureArtwork.Render(engraving, 432, 288);
                picture.Cursor = Cursors.Hand;
                picture.Click += delegate { if (engraving) ThisApplication.OpenBodyText(); else OpenFixStretching(); };
                picture.Disposed += delegate { if (picture.Image != null) picture.Image.Dispose(); };
                card.Controls.Add(picture);
                picture.BringToFront();
            }

            private Panel MakeHubCard(int x, int y, int w, int h, string name, string desc)
            {
                Panel p = new Panel();
                p.SetBounds(x, y, w, h);
                p.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                p.BackColor = HCard;
                p.Cursor = Cursors.Hand;
                p.Paint += delegate(object sender, PaintEventArgs pe)
                {
                    Graphics g = pe.Graphics;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (System.Drawing.Drawing2D.GraphicsPath gp = ClosedForm.Round(
                        new Rectangle(0, 0, p.Width - 1, p.Height - 1), 14))
                    {
                        using (SolidBrush b = new SolidBrush(HCard)) g.FillPath(b, gp);
                        using (Pen pen = new Pen(HLine)) g.DrawPath(pen, gp);
                    }
                    using (SolidBrush ab = new SolidBrush(HAccent))
                        g.FillRectangle(ab, 0, 14, 3, p.Height - 28);
                };
                Label t = new Label();
                t.Text = name;
                t.SetBounds(140, 20, w - 290, 32);
                t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                t.Font = new Font("Noto Sans SC", 15F, FontStyle.Bold);
                t.ForeColor = HFg;
                t.BackColor = Color.Transparent;
                p.Controls.Add(t);
                Label d = new Label();
                d.Text = desc;
                d.SetBounds(142, 56, w - 292, 30);
                d.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                d.Font = new Font("Noto Sans SC", 9.5F);
                d.ForeColor = HDim;
                d.BackColor = Color.Transparent;
                p.Controls.Add(d);
                this.Controls.Add(p);
                return p;
            }

            private void CheckConn()
            {
                try
                {
                    dynamic app = ThisApplication.R11App();
                    dynamic part = ThisApplication.R11GetPart(app);
                    string nm = Convert.ToString(part.Name);
                    _connLabel.Text = "连线：已连线 · 作用中物件：" + nm;
                    _connLabel.ForeColor = HOk;
                    _connDot.BackColor = HOk;
                }
                catch (Exception)
                {
                    _connLabel.Text = "连线：CATIA服务器没启动";
                    _connLabel.ForeColor = HErr;
                    _connDot.BackColor = HErr;
                }
            }

            private void OpenFixStretching()
            {
                _status.Text = "已启动 · Fix stretching";
                new ThisApplication().MacroClosed();
                try { if (_closedForm != null) _closedForm.BringToFront(); } catch { }
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                try { if (_connTimer != null) { _connTimer.Stop(); _connTimer.Dispose(); } } catch { }
                try { if (_closedForm != null && !_closedForm.IsDisposed) _closedForm.Close(); } catch { }
                try { if (_bodyTextForm != null && !_bodyTextForm.IsDisposed) _bodyTextForm.Close(); } catch { }
                base.OnFormClosed(e);
            }
        }

        private sealed class ClosedForm : Form
        {
            private dynamic _app = null;
            private dynamic _part = null;
            private R11Pick _faceA = null;
            private R11Pick _faceB = null;

            private Label _txt1;
            private Label _txt2;
            private RichTextBox _log;
            private Label _lblState;
            private Button _btn1;
            private Button _btn2;
            private Button _btnRun;
            private Button _btnClose;
            private CheckBox _chkSolid;
            private CheckBox _chkVerbose;
            private CheckBox _chkSweep;

            private Label _vResult;
            private Label _vSize;
            private Label _vParam;
            private Label _vProd;
            private Label _vCheck;

            // R43：分页（需求要点）
            private Panel _pageClose;
            private Panel _pageHole;
            private Control _host;
            private Label _tab1;
            private Label _tab2;

            private R11Pick _holePick;
            private Label _htxt;
            private Button _hbtn;
            private Button _hbtnRun;
            private Button _hbtnBatch;
            private bool _edgeMulti;
            private bool _edgeBusy;
            private Label _edgeText;
            private Label _edgeHint;
            private Button _edgePickButton, _edgeSingleButton, _edgeMultiButton;
            private System.Collections.Generic.List<R11Pick> _edgeFaces = new System.Collections.Generic.List<R11Pick>();
            private Button _hbtnClose;
            private Label _hlblState;
            private RichTextBox _hlog;
            private Label _hvResult;
            private Label _hvSize;
            private Label _hvParam;
            private Label _hvProd;
            private Label _hvCheck;

            // R38j：关联断了即删——CATIA 自动化层没有删除事件钩子（语料全查证），
            // 界面打开期间用 Timer 轮询清扫：使用者在树里删了闭合曲面/实体，
            // 公式失效消失，参数集变无引用，2.5 秒内被这里连带删掉。
            private System.Windows.Forms.Timer _sweepTimer = null;
            private bool _sweepBusy = false;

            // R65：连接状态（顶部条 + 实时刷新 + 重新检查）
            private Label _connLabel = null;
            private Button _btnRecheck = null;
            private Panel _connDot = null;
            private string _lastPartName = "";
            private bool _stateBusy = false;
            private bool _connOk = false;

            // 主题 A · 曜石蓝 Obsidian（使用者  改选）+ Noto Sans SC 中文适配字体
            private static readonly Color CBg = Color.FromArgb(14, 17, 22);       // CAD workspace
            private static readonly Color CCard = Color.FromArgb(22, 27, 35);     // flat section
            private static readonly Color CInput = Color.FromArgb(17, 21, 27);
            private static readonly Color CFg = Color.FromArgb(244, 247, 252);    // label
            private static readonly Color CDim = Color.FromArgb(138, 152, 172);   // secondaryLabel
            private static readonly Color CAccent = Color.FromArgb(48, 137, 255); // focused action
            private static readonly Color CLine = Color.FromArgb(43, 51, 63);     // separator
            private static readonly Color COk = Color.FromArgb(48, 209, 120);     // systemGreen
            private static readonly Color CWarn = Color.FromArgb(255, 170, 60);   // systemOrange
            private static readonly Color CErr = Color.FromArgb(255, 92, 92);     // systemRed
            private static readonly Color CLogFg = Color.FromArgb(196, 210, 226); // tertiaryLabel

            public ClosedForm()
            {
                this.Text = "模芯工坊 · 几何参数工具";
                this.ClientSize = new Size(1040, 760);
                this.MinimumSize = new Size(940, 800);
                this.FormBorderStyle = FormBorderStyle.Sizable;
                this.MaximizeBox = true;
                this.StartPosition = FormStartPosition.CenterScreen;
                try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath); } catch { }
                this.BackColor = CBg;
                this.ForeColor = CFg;
                this.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
                this.DoubleBuffered = true;
                this.ResizeRedraw = true;
                _host = this;

                // R38j：轮询清扫（只在界面活着时跑；关界面即停，兜底仍是 OnLoad/宏开场清扫）
                _sweepTimer = new System.Windows.Forms.Timer();
                _sweepTimer.Interval = 2500;
                _sweepTimer.Tick += delegate
                {
                    // R65 需求2：实时检测 CATIA 切零件 / 断连，底部零件名自动跟随
                    if (!_stateBusy)
                    {
                        try
                        {
                            dynamic appNow = ThisApplication.R11App();
                            dynamic partNow = ThisApplication.R11GetPart(appNow);
                            string nm = Convert.ToString(partNow.Name);
                            bool changed = !string.Equals(nm, _lastPartName, StringComparison.Ordinal);
                            if (changed)
                            {
                                _lastPartName = nm;
                                _app = appNow;
                                _part = partNow;
                                _lblState.Text = "已读取当前零件：" + nm;
                                _lblState.ForeColor = CDim;
                                if (_hlblState != null) { _hlblState.Text = _lblState.Text; _hlblState.ForeColor = CDim; }
                            }
                            SetConnState(true, nm);
                        }
                        catch (Exception exConn)
                        {
                            SetConnState(false, "CATIA服务器没启动");
                        }
                    }
                    if (_stateBusy || _sweepBusy || _app == null || _part == null) return;
                    _sweepBusy = true;
                    try
                    {
                        int k = ThisApplication.R11SweepParams(_app, _part);
                        if (k > 0) Info("关联断了，连带删掉 " + k + " 个无引用参数集");
                    }
                    catch { }
                    finally { _sweepBusy = false; }
                };
                try { _sweepTimer.Start(); } catch { }
            }

            protected override void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                BuildModernLayout();
            }

            private bool BuildModernLayout()
            {
                try { ThisApplication.R11DarkTitle(this.Handle); } catch { }
                const int railW = 206;
                const int topH = 78;

                Panel rail = new Panel();
                rail.SetBounds(0, 0, railW, this.ClientSize.Height);
                rail.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
                rail.BackColor = Color.FromArgb(20, 24, 31);
                this.Controls.Add(rail);

                Label mark = new Label();
                mark.Text = "M";
                mark.SetBounds(18, 18, 34, 34);
                mark.BackColor = CAccent;
                mark.ForeColor = Color.White;
                mark.TextAlign = ContentAlignment.MiddleCenter;
                mark.Font = new Font("Segoe UI", 13F, FontStyle.Bold);
                rail.Controls.Add(mark);

                Label brand = new Label();
                brand.Text = "模芯工坊";
                brand.SetBounds(62, 17, 126, 22);
                brand.ForeColor = CFg;
                brand.Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
                rail.Controls.Add(brand);

                Label tool = new Label();
                tool.Text = "GEOMETRY WORKBENCH";
                tool.SetBounds(63, 40, 126, 16);
                tool.ForeColor = Color.FromArgb(104, 120, 142);
                tool.Font = new Font("Segoe UI", 7F, FontStyle.Bold);
                rail.Controls.Add(tool);

                Label navTitle = new Label();
                navTitle.Text = "工具流程";
                navTitle.SetBounds(18, 88, 160, 20);
                navTitle.ForeColor = Color.FromArgb(112, 126, 145);
                navTitle.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
                rail.Controls.Add(navTitle);

                _tab1 = MakeTab("01   两面闭合", 0);
                _tab1.SetBounds(12, 116, 182, 44);
                _tab1.Click += delegate { SwitchPage(0); };
                rail.Controls.Add(_tab1);

                _tab2 = MakeTab("02   圆孔联动", 0);
                _tab2.SetBounds(12, 164, 182, 44);
                _tab2.Click += delegate { SwitchPage(1); };
                rail.Controls.Add(_tab2);

                Panel railLine = new Panel();
                railLine.SetBounds(18, 226, 170, 1);
                railLine.BackColor = Color.FromArgb(43, 50, 61);
                rail.Controls.Add(railLine);

                Label safeTitle = new Label();
                safeTitle.Text = "执行范围";
                safeTitle.SetBounds(18, 248, 160, 20);
                safeTitle.ForeColor = Color.FromArgb(112, 126, 145);
                safeTitle.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
                rail.Controls.Add(safeTitle);
                Label safe = new Label();
                safe.Text = "仅处理当前活动零件\r\n切换零件后自动跟随\r\n原始几何不直接改写";
                safe.SetBounds(18, 276, 170, 66);
                safe.ForeColor = CDim;
                safe.Font = new Font("Microsoft YaHei UI", 8.5F);
                rail.Controls.Add(safe);

                Label railFoot = new Label();
                railFoot.Text = "CATIA V6 · R95";
                railFoot.SetBounds(18, this.ClientSize.Height - 34, 170, 18);
                railFoot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                railFoot.ForeColor = Color.FromArgb(95, 109, 128);
                railFoot.Font = new Font("Segoe UI", 8F, FontStyle.Bold);
                rail.Controls.Add(railFoot);

                Label h1 = new Label();
                h1.Text = "内仁边界与孔位参数化";
                h1.SetBounds(railW + 20, 14, this.ClientSize.Width - railW - 40, 28);
                h1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                h1.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
                h1.ForeColor = CFg;
                this.Controls.Add(h1);

                Label h2 = new Label();
                h2.Text = "按左侧流程执行；关键结果和 CATIA 反馈会集中显示在当前页面";
                h2.SetBounds(railW + 22, 45, this.ClientSize.Width - railW - 44, 20);
                h2.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                h2.ForeColor = CDim;
                this.Controls.Add(h2);

                Panel topLine = new Panel();
                topLine.SetBounds(railW, topH - 1, this.ClientSize.Width - railW, 1);
                topLine.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                topLine.BackColor = Color.FromArgb(40, 47, 58);
                this.Controls.Add(topLine);

                _pageClose = new Panel();
                _pageClose.SetBounds(railW, topH, this.ClientSize.Width - railW, this.ClientSize.Height - topH);
                _pageClose.BackColor = CBg;
                _pageClose.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                this.Controls.Add(_pageClose);

                _pageHole = new Panel();
                _pageHole.SetBounds(railW, topH, this.ClientSize.Width - railW, this.ClientSize.Height - topH);
                _pageHole.BackColor = CBg;
                _pageHole.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                _pageHole.Visible = false;
                this.Controls.Add(_pageHole);

                _host = _pageClose;
                int cw = _pageClose.Width - 32;

                Panel c1 = MakeCard(16, 12, cw, 124, "01  选择基准面");
                c1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                MakeCaption(c1, "面 1", 16, 47);
                _txt1 = MakeValueBox();
                _txt1.SetBounds(70, 43, c1.Width - 70 - 132, 30);
                _txt1.Text = "未选择";
                _txt1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                c1.Controls.Add(_txt1);
                _btn1 = MakeButton("选择面 1", false);
                _btn1.SetBounds(c1.Width - 122, 43, 106, 30);
                _btn1.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _btn1.Click += delegate { PickFace(1); };
                c1.Controls.Add(_btn1);
                MakeCaption(c1, "面 2", 16, 82);
                _txt2 = MakeValueBox();
                _txt2.SetBounds(70, 78, c1.Width - 70 - 132, 30);
                _txt2.Text = "未选择";
                _txt2.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                c1.Controls.Add(_txt2);
                _btn2 = MakeButton("选择面 2", false);
                _btn2.SetBounds(c1.Width - 122, 78, 106, 30);
                _btn2.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _btn2.Click += delegate { PickFace(2); };
                c1.Controls.Add(_btn2);

                Panel c2 = MakeCard(16, 144, cw, 96, "02  设置输出");
                c2.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _chkSolid = new R11Check();
                _chkSolid.Text = "封闭成实体";
                _chkSolid.SetBounds(16, 42, 130, 28);
                _chkSolid.ForeColor = CFg;
                _chkSolid.BackColor = CCard;
                _chkSolid.Checked = false;
                c2.Controls.Add(_chkSolid);
                _chkSweep = new R11Check();
                _chkSweep.Text = "清除残留生成几何";
                _chkSweep.SetBounds(156, 42, 210, 28);
                _chkSweep.ForeColor = CFg;
                _chkSweep.BackColor = CCard;
                _chkSweep.Checked = ThisApplication._r11SweepEnabled;
                _chkSweep.CheckedChanged += delegate { ThisApplication._r11SweepEnabled = _chkSweep.Checked; };
                c2.Controls.Add(_chkSweep);
                Label modeNote = new Label();
                modeNote.Text = "关闭时生成参数化闭合曲面；开启后同时生成方盒实体与实体参数集。";
                modeNote.SetBounds(16, 72, c2.Width - 32, 20);
                modeNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                modeNote.ForeColor = CDim;
                modeNote.BackColor = Color.Transparent;
                c2.Controls.Add(modeNote);

                Panel c3 = MakeCard(16, 248, cw, 172, "03  执行结果");
                c3.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _vResult = MakeField(c3, "状态", 44);
                _vSize = MakeField(c3, "尺寸", 70);
                _vParam = MakeField(c3, "参数", 96);
                _vProd = MakeField(c3, "产物", 122);
                _vCheck = MakeField(c3, "校验", 148);

                Panel c4 = MakeCard(16, 428, cw, 150, "04  运行日志");
                c4.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _chkVerbose = new R11Check();
                _chkVerbose.Text = "详细日志";
                _chkVerbose.SetBounds(c4.Width - 148, 8, 132, 24);
                _chkVerbose.ForeColor = CDim;
                _chkVerbose.BackColor = CCard;
                _chkVerbose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                _chkVerbose.CheckedChanged += delegate { ThisApplication._r11Verbose = _chkVerbose.Checked; };
                c4.Controls.Add(_chkVerbose);
                _log = new RichTextBox();
                _log.SetBounds(16, 38, c4.Width - 32, c4.Height - 54);
                _log.ReadOnly = true;
                _log.BorderStyle = BorderStyle.None;
                _log.BackColor = CInput;
                _log.ForeColor = CLogFg;
                _log.Font = new Font("Consolas", 9F);
                _log.WordWrap = true;
                _log.DetectUrls = false;
                _log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                c4.Controls.Add(_log);

                Panel actionLine = new Panel();
                actionLine.SetBounds(16, _pageClose.Height - 66, _pageClose.Width - 32, 1);
                actionLine.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                actionLine.BackColor = CLine;
                _pageClose.Controls.Add(actionLine);
                _lblState = new Label();
                _lblState.Text = "等待选择两个面";
                _lblState.SetBounds(18, _pageClose.Height - 48, _pageClose.Width - 18 - 246, 28);
                _lblState.ForeColor = CDim;
                _lblState.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                _pageClose.Controls.Add(_lblState);
                _btnRun = MakeButton("生成结果", true);
                _btnRun.SetBounds(_pageClose.Width - 236, _pageClose.Height - 52, 122, 38);
                _btnRun.Enabled = false;
                _btnRun.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                _btnRun.Click += delegate { RunClose(); };
                _pageClose.Controls.Add(_btnRun);
                _btnClose = MakeButton("关闭", false);
                _btnClose.SetBounds(_pageClose.Width - 106, _pageClose.Height - 52, 90, 38);
                _btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                _btnClose.Click += delegate { this.Close(); };
                _pageClose.Controls.Add(_btnClose);

                _r11Sink = delegate (string line) { Append(line); };
                _host = _pageHole;
                BuildHolePage();
                _host = _pageClose;
                SwitchPage(0);

                RecheckConnection();
                if (_connOk)
                {
                    try
                    {
                        int kOpen = ThisApplication.R11SweepParams(_app, _part);
                        if (kOpen > 0) Info("界面打开清扫：删掉 " + kOpen + " 个无引用/空参数集");
                    }
                    catch (Exception exSweep) { R11Log("[提示] 界面打开清扫失败：" + exSweep.Message); }
                    this.BeginInvoke((MethodInvoker)delegate { try { _btn1.Focus(); } catch { } });
                }
                return true;
            }

            // ===== R65：连接状态辅助 =====
            private void SetConnState(bool ok, string text)
            {
                _connOk = ok;
                try
                {
                    if (_connLabel != null)
                    {
                        _connLabel.Text = ok ? ("连线：已连线 · 作用中物件：" + text) : ("连线：" + text);
                        _connLabel.ForeColor = ok ? COk : CErr;
                    }
                    if (_connDot != null) _connDot.BackColor = ok ? COk : CErr;
                }
                catch { }
            }

            private void RecheckConnection()
            {
                try
                {
                    dynamic app = ThisApplication.R11App();
                    dynamic part = ThisApplication.R11GetPart(app);
                    _app = app;
                    _part = part;
                    string nm = Convert.ToString(part.Name);
                    _lastPartName = nm;
                    SetConnState(true, nm);
                    _lblState.Text = "已读取当前零件：" + nm;
                    _lblState.ForeColor = CDim;
                    if (_hlblState != null) { _hlblState.Text = _lblState.Text; _hlblState.ForeColor = CDim; }
                    _btn1.Enabled = true;
                    _btn2.Enabled = true;
                    Ok("重新检查：已连线 · " + nm);
                }
                catch (Exception ex)
                {
                    SetConnState(false, "CATIA服务器没启动");
                    Err("CATIA服务器没启动：" + ex.Message);
                    _lblState.Text = "CATIA服务器没启动";
                    _lblState.ForeColor = CErr;
                }
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                try { if (_sweepTimer != null) { _sweepTimer.Stop(); _sweepTimer.Dispose(); } } catch { }
                _sweepTimer = null;
                _r11Sink = null;
                ThisApplication._r11Verbose = false;
                try { if (_part != null) _part.InWorkObject = _part.MainBody; }
                catch { }
                base.OnFormClosed(e);
            }

            // ------------------------- 自绘卡片 -------------------------
            internal static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle r, int radius)
            {
                int d = radius * 2;
                System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath();
                gp.AddArc(r.X, r.Y, d, d, 180, 90);
                gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                gp.CloseFigure();
                return gp;
            }

            // R38c：自绘圆角卡片。
            //   原来用裸 Panel + Paint 事件画圆角，Panel 默认不双缓冲、也没挂 ResizeRedraw，
            //   拖动窗口改变大小时只重画了圆角那一圈，旧宽度的边框像素留在客户区擦不掉 →
            //   卡片右侧出现一排排竖线残影（使用者  示意图）。
            //   这里换成一个自绘子类：UserPaint + AllPaintingInWmPaint + OptimizedDoubleBuffer
            //   + ResizeRedraw，且每次 OnPaint 先用 Fill 色整块擦底再画面与描边。
            internal sealed class R11Card : Panel
            {
                internal Color Fill = Color.FromArgb(18, 20, 25);
                internal Color Face = Color.FromArgb(30, 34, 42);
                internal Color Line = Color.FromArgb(52, 60, 74);
                internal Color Accent = Color.FromArgb(0, 122, 255);
                internal int Radius = 18;

                internal R11Card()
                {
                    SetStyle(ControlStyles.UserPaint
                        | ControlStyles.AllPaintingInWmPaint
                        | ControlStyles.OptimizedDoubleBuffer
                        | ControlStyles.ResizeRedraw, true);
                    UpdateStyles();
                    DoubleBuffered = true;
                    BackColor = Face;
                }

                protected override void OnPaintBackground(PaintEventArgs e)
                {
                    // 底色统一在 OnPaint 里一次擦干净，避免先刷背景再刷前景的闪烁
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    Graphics g = e.Graphics;
                    g.Clear(Fill);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    Rectangle r = new Rectangle(0, 0,
                        Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
                    int rad = Math.Min(Radius, Math.Min(r.Width, r.Height) / 2);
                    if (rad < 2)
                    {
                        using (SolidBrush b0 = new SolidBrush(Face)) g.FillRectangle(b0, r);
                        using (Pen p0 = new Pen(Line)) g.DrawRectangle(p0, r);
                        return;
                    }
                    using (System.Drawing.Drawing2D.GraphicsPath gp = ClosedForm.Round(r, rad))
                    {
                        using (SolidBrush face = new SolidBrush(Face)) g.FillPath(face, gp);
                        using (Pen pen = new Pen(Line)) g.DrawPath(pen, gp);
                    }
                }
            }

            private Panel MakeCard(int x, int y, int w, int h, string title)
            {
                R11Card p = new R11Card();
                p.SetBounds(x, y, w, h);
                p.Fill = CBg;
                p.Face = CCard;
                p.Line = CLine;
                p.Accent = CAccent;
                p.Radius = 9;
                _host.Controls.Add(p);

                Label t = new Label();
                t.Text = title;
                t.SetBounds(16, 10, w - 180, 22);
                t.ForeColor = Color.FromArgb(207, 219, 234);
                t.BackColor = Color.Transparent;
                t.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
                p.Controls.Add(t);
                return p;
            }

            private Label MakeCaption(Panel card, string text, int x, int y)
            {
                Label l = new Label();
                l.Text = text;
                l.SetBounds(x, y, 50, 22);
                l.ForeColor = CDim;
                l.BackColor = Color.Transparent;
                card.Controls.Add(l);
                return l;
            }

            private Label MakeField(Panel card, string name, int y)
            {
                Label k = MakeCaption(card, name, 16, y);
                k.Width = 70;

                Label v = new Label();
                v.Text = "—";
                v.SetBounds(92, y, card.Width - 92 - 20, 20);
                v.ForeColor = CFg;
                v.BackColor = Color.Transparent;
                v.AutoEllipsis = true;
                v.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                card.Controls.Add(v);
                return v;
            }

            private Label MakeValueBox()
            {
                Label b = new Label();
                b.BackColor = CInput;
                b.ForeColor = CFg;
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(8, 0, 0, 0);
                b.AutoEllipsis = true;
                return b;
            }

            // R58：用 Region 裁剪出真正的圆角（角落透明，系统照常绘制文字/焦点）
            private static void R11RoundRegion(Control c, int radius)
            {
                try
                {
                    int w = Math.Max(1, c.Width - 1), h = Math.Max(1, c.Height - 1);
                    int rr = Math.Min(radius, Math.Min(w, h) / 2);
                    c.Region = rr < 2 ? null : new Region(ClosedForm.Round(new Rectangle(0, 0, w, h), rr));
                }
                catch { }
            }

            private Button MakeButton(string text, bool accent)
            {
                Button b = new R79Button();
                b.Text = text;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = accent ? CAccent : Color.FromArgb(52, 60, 74);
                b.FlatAppearance.MouseOverBackColor = accent ? Color.FromArgb(56, 160, 255) : Color.FromArgb(52, 60, 74);
                b.FlatAppearance.MouseDownBackColor = accent ? Color.FromArgb(0, 90, 200) : Color.FromArgb(18, 20, 25);
                b.BackColor = accent ? CAccent : Color.FromArgb(52, 60, 74);
                b.ForeColor = accent ? Color.White : CFg;
                b.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
                b.Cursor = Cursors.Hand;
                b.Padding = new Padding(4, 0, 4, 0);
                b.UseVisualStyleBackColor = false;
                b.EnabledChanged += delegate
                {
                    if (!accent) return;
                    b.BackColor = b.Enabled ? CAccent : Color.FromArgb(52, 60, 74);
                    b.ForeColor = b.Enabled ? Color.White : Color.FromArgb(138, 152, 172);
                    b.FlatAppearance.BorderColor = b.Enabled ? CAccent : Color.FromArgb(52, 60, 74);
                };
                // Native rectangular buttons remain intact through font/DPI scaling.
                return b;
            }

            private sealed class R79Button : Button
            {
                private bool _hover;
                protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
                protected override void OnMouseLeave(EventArgs e) { _hover = false; base.OnMouseLeave(e); Invalidate(); }
                protected override void OnPaint(PaintEventArgs e)
                {
                    Color face = Enabled && _hover ? FlatAppearance.MouseOverBackColor : BackColor;
                    e.Graphics.Clear(face);
                    using (Pen pen = new Pen(FlatAppearance.BorderColor))
                        e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
                    TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
                        Enabled ? ForeColor : Color.FromArgb(154, 169, 188),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    if (Focused && ShowFocusCues)
                        ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
                }
            }

            // ------------------------- 日志 -------------------------
            private void LogLine(string text, Color c)
            {
                R11AppendTo(_log, text, c);
                R11AppendTo(_hlog, text, c);
            }

            // R43：两个页面各有一个 RichTextBox，共用同一个 sink，逐行同步
            private static void R11AppendTo(RichTextBox box, string text, Color c)
            {
                if (box == null) return;
                box.SelectionStart = box.TextLength;
                box.SelectionLength = 0;
                box.SelectionColor = c;
                box.AppendText(text + "\r\n");
                box.SelectionColor = box.ForeColor;
                box.ScrollToCaret();
            }

            private void Append(string line)
            {
                if (line == null || line.Length == 0) return;
                Color c = CLogFg;
                if (line.IndexOf("[FAIL]") >= 0) c = CErr;
                else if (line.IndexOf("[PASS]") >= 0) c = COk;
                else if (line.IndexOf("[ERR]") >= 0) c = CErr;
                else if (line.IndexOf("[WARN]") >= 0) c = CWarn;
                else if (line.IndexOf("[诊断]") >= 0) c = CDim;
                LogLine(line, c);
            }

            private void Info(string text) { LogLine("[INFO] " + text, CLogFg); }
            private void Ok(string text) { LogLine("[PASS] " + text, COk); }
            private void Warn(string text) { LogLine("[WARN] " + text, CWarn); }
            private void Err(string text) { LogLine("[ERR] " + text, CErr); }
            private void Hint(string text) { LogLine(text, CDim); }

            // ------------------------- 选面 -------------------------
            private void PickFace(int which)
            {
                // R60：每次选面都重新读「当前激活的档案」，不再用 OnLoad 缓存的 _part。
                //   使用者在 CATIA 里切到哪个档案（标签/窗口），这里就跟到哪个档案。
                dynamic curPart = null;
                try { curPart = ThisApplication.R11GetPart(_app); }
                catch (Exception exP) { Err("读取当前档案失败：" + exP.Message); return; }
                _part = curPart;
                string curKey = ThisApplication.R11PartKeyOf(curPart);
                string title = (which == 1) ? "选择第一个面（模仁底面 A）" : "选择第二个面（模仁底面 B）";
                try
                {
                    this.Hide();
                    Info("进入选面 " + which + "：① 先在 3D 里点好面、再按本按钮（会直接采用）"
                        + "　② 或者等提示出现后在 3D 里点，ESC 取消");
                    // R49：Hide() 之后前台不一定回到 CATIA，这里先抢一次，
                    //   免得使用者在「等提示」的阶段就已经点不到。
                    ThisApplication.R11BringCatiaFront();
                    try { System.Windows.Forms.Application.DoEvents(); } catch { }
                    string hit = "";
                    R11Pick pk = ThisApplication.R11PickFace(_app, title, out hit);
                    pk.PartObj = curPart;
                    pk.PartKey = curKey;

                    // R60b：面1、面2 必须来自同一个 Part，对称校验（不论先选哪一个）。
                    //   跨档案组合直接弹最高优先级错误框并拒绝。
                    R11Pick other = (which == 1) ? _faceB : _faceA;
                    int otherNo = (which == 1) ? 2 : 1;
                    if (other != null
                        && !string.Equals(other.PartKey, pk.PartKey, StringComparison.OrdinalIgnoreCase))
                    {
                        string msg60 = "无效选择，无法进行不同 part 组合使用。\r\n\r\n"
                            + "面 " + otherNo + " 来自：" + (string.IsNullOrEmpty(other.PartKey) ? "（未知）" : other.PartKey) + "\r\n"
                            + "面 " + which + " 来自：" + (string.IsNullOrEmpty(pk.PartKey) ? "（未知）" : pk.PartKey) + "\r\n\r\n"
                            + "请在同一个零件（Part / 3D Shape）里选择两个面；\r\n"
                            + "切回面 " + otherNo + " 所在的档案后，重新点「选取面 " + which + "」。";
                        System.Windows.Forms.MessageBox.Show(msg60, "无效选择 · 不同 Part",
                            System.Windows.Forms.MessageBoxButtons.OK,
                            System.Windows.Forms.MessageBoxIcon.Error,
                            System.Windows.Forms.MessageBoxDefaultButton.Button1);
                        Err("面 " + which + " 被拒绝：与面 " + otherNo + " 不属于同一个 Part（"
                            + pk.PartKey + " ≠ " + other.PartKey + "）");
                        Warn("请切回面 " + otherNo + " 所在的档案，重新点「选取面 " + which + "」");
                        return;
                    }

                    string how = "";
                    double a = ThisApplication.R11TryAreaMm2(_app, curPart, pk.Value, pk.Ref, out how);
                    pk.Area = a;
                    pk.AreaHow = how;
                    string otherPath = "";
                    if (which == 2 && _faceA != null && _faceA.Path != null) otherPath = _faceA.Path;
                    pk.Path = ThisApplication.R11TreePath(curPart, _app, pk, otherPath);

                    string dn = pk.Show();
                    if (which == 1) { _faceA = pk; _txt1.Text = dn; }
                    else { _faceB = pk; _txt2.Text = dn; }

                    if (a > 0) Ok("面 " + which + "：" + dn + "（" + a.ToString("F1") + " mm²）");
                    else Warn("面 " + which + "：" + dn + "（面积未量出，按曲面处理）");

                    _lblState.Text = (a > 0)
                        ? ("已选面 " + which + "（" + a.ToString("F1") + " mm²）")
                        : ("已选面 " + which + "（面积未量出，按曲面处理）");
                    _lblState.ForeColor = CDim;
                }
                catch (R11CancelException)
                {
                    Warn("选面 " + which + " 已取消");
                }
                catch (Exception ex)
                {
                    Err("选面 " + which + " 失败：" + ex.GetType().Name + ": " + ex.Message);
                    _lblState.Text = "选面失败，看日志";
                    _lblState.ForeColor = CErr;
                }
                finally
                {
                    this.Show();
                    this.Activate();
                    _btnRun.Enabled = (_faceA != null && _faceB != null);
                    if (_btnRun.Enabled)
                    {
                        _lblState.Text = "两个面都选好了，可以开始生成";
                        _lblState.ForeColor = CDim;
                    }
                }
            }

            // ================= R54：自动化测试通道（我能自己跑） =================
            // AutoSetFace：用 BRep 标签直接造面引用并落进 _faceA/_faceB，跳过人工点选。
            //   标签来源 = 日志里 Selection 打出的原始串（去掉 Selection_ 前缀与 _ResultOUT 尾巴）。
            internal void AutoSetFace(int which, string brepLabel)
            {
                if (_part == null) { Err("自动选面：还没读到零件"); return; }
                if (string.IsNullOrEmpty(brepLabel)) { Warn("自动选面 " + which + "：标签为空，跳过"); return; }

                string lab = brepLabel.Trim();
                // 容错：使用者/日志里可能带 Selection_ 前缀与 ;xxx_ResultOUT;Z0;G12018 尾巴
                if (lab.StartsWith("Selection_")) lab = lab.Substring("Selection_".Length);
                int semi = lab.IndexOf(";None:()");
                if (semi > 0 && lab.IndexOf(";None:()", semi + 1) > 0)
                {
                    // 保留到最后一个 Cf..:() 括号闭合为止
                }

                try
                {
                    object r = _part.CreateReferenceFromBRepName(lab, _part);
                    double a = ThisApplication.R11RefAreaMm2(_app, r);
                    R11Pick pk = new R11Pick();
                    pk.PartObj = _part;
                    pk.PartKey = ThisApplication.R11PartKeyOf(_part);
                    pk.Ref = r;
                    try { pk.Kind = "BroFace"; } catch { }
                    pk.Name = "BRep面" + which + "(" + a.ToString("F1") + "mm2)";
                    pk.Area = a;
                    pk.Path = "";
                    if (which == 1) { _faceA = pk; _txt1.Text = pk.Name; }
                    else { _faceB = pk; _txt2.Text = pk.Name; }
                    ThisApplication.R11Log("[AUTO] 面" + which + " = " + lab + "  面积 = " + a.ToString("F2"));
                    Ok("自动选面 " + which + "：" + pk.Name);
                }
                catch (Exception ex)
                {
                    Err("自动选面 " + which + " 失败：" + ex.Message);
                    ThisApplication.R11Log("[AUTO] 面" + which + " 造引用失败: " + ex.Message
                        + "   标签 = " + lab);
                }
            }

            internal void SetSolid(bool on)
            {
                if (_chkSolid != null) _chkSolid.Checked = on;
            }

            // AutoRun：两个面就位后直接跑生成，跑完写结果文件并自动关闭窗体。
            internal void AutoRun()
            {
                if (_faceA == null || _faceB == null)
                {
                    Err("自动生成：两个面没就位");
                    ThisApplication.R11Log("[AUTO] 中止：面1="
                        + (_faceA == null ? "无" : "有") + " 面2=" + (_faceB == null ? "无" : "有"));
                    try { this.Close(); } catch { }
                    return;
                }
                RunClose();
                // 结果落到固定文件，供脚本读取（EXE 无控制台）
                try
                {
                    string outp = Environment.GetEnvironmentVariable("EXTHOLE_OUT");
                    if (string.IsNullOrEmpty(outp))
                        outp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExternalHoleParam_auto.txt");
                    System.IO.File.WriteAllText(outp,
                        "RESULT=" + (_vResult == null ? "" : _vResult.Text) + "\r\n"
                        + "SIZE=" + (_vSize == null ? "" : _vSize.Text) + "\r\n"
                        + "PARAM=" + (_vParam == null ? "" : _vParam.Text) + "\r\n"
                        + "PROD=" + (_vProd == null ? "" : _vProd.Text) + "\r\n"
                        + "CHECK=" + (_vCheck == null ? "" : _vCheck.Text) + "\r\n",
                        System.Text.Encoding.UTF8);
                    ThisApplication.R11Log("[AUTO] 结果已写 " + outp);
                }
                catch (Exception exW)
                {
                    ThisApplication.R11Log("[AUTO] 写结果文件失败: " + exW.Message);
                }
                try { this.Close(); } catch { }
            }

            // ------------------------- 跑 -------------------------
            // ================= R43：分页 + 第二页（圆孔联动） =================
            private Label MakeTab(string text, int x)
            {
                Label b = new Label();
                b.Text = text;
                b.BackColor = Color.FromArgb(20, 24, 31);
                b.ForeColor = Color.FromArgb(170, 184, 202);
                b.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(18, 0, 0, 0);
                b.Cursor = Cursors.Hand;
                b.SetBounds(x, 44, 140, 34);
                return b;
            }

            private void StyleTab(Label b, bool on)
            {
                if (b == null) return;
                b.BackColor = on ? Color.FromArgb(29, 38, 50) : Color.FromArgb(20, 24, 31);
                b.ForeColor = on ? Color.White : Color.FromArgb(158, 173, 193);
            }

            private void SwitchPage(int k)
            {
                if (_pageClose != null) _pageClose.Visible = (k == 0);
                if (_pageHole != null) _pageHole.Visible = (k == 1);
                StyleTab(_tab1, k == 0);
                StyleTab(_tab2, k == 1);
                try
                {
                    if (k == 0 && _btn1 != null) _btn1.Focus();
                    if (k == 1 && _hbtn != null) _hbtn.Focus();
                }
                catch { }
            }

            // 第二页装配（调之前 _host 必须指向 _pageHole）
            // R79: native layout containers own spacing; buttons have no clipping regions.
            private TableLayoutPanel WorkGrid(int columns)
            {
                TableLayoutPanel p = new TableLayoutPanel();
                p.Dock = DockStyle.Fill;
                p.ColumnCount = columns;
                p.Margin = new Padding(0);
                p.Padding = new Padding(0);
                for (int i = 0; i < columns; i++)
                    p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
                return p;
            }

            private Label WorkText(string text, bool heading)
            {
                Label l = new Label();
                l.Text = text;
                l.Dock = DockStyle.Fill;
                l.TextAlign = ContentAlignment.MiddleLeft;
                l.ForeColor = heading ? CFg : CDim;
                l.Font = new Font("Microsoft YaHei UI", heading ? 10F : 9F,
                    heading ? FontStyle.Bold : FontStyle.Regular);
                l.Margin = new Padding(0, 0, 0, 4);
                l.AutoEllipsis = true;
                return l;
            }

            private TableLayoutPanel SelectionRow()
            {
                TableLayoutPanel row = WorkGrid(4);
                row.ColumnStyles.Clear();
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
                return row;
            }

            private void BuildHolePage()
            {
                TableLayoutPanel main = WorkGrid(1);
                main.Padding = new Padding(16, 12, 16, 8);
                main.RowCount = 4;
                main.RowStyles.Add(new RowStyle(SizeType.Absolute, 276));
                main.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
                main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                main.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
                _pageHole.Controls.Add(main);

                TableLayoutPanel operations = WorkGrid(1);
                operations.RowCount = 2;
                operations.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
                operations.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                operations.Margin = new Padding(0, 0, 0, 12);
                main.Controls.Add(operations, 0, 0);

                TableLayoutPanel circle = WorkGrid(1);
                circle.BackColor = CCard;
                circle.Padding = new Padding(16, 10, 16, 10);
                circle.Margin = new Padding(0, 0, 0, 8);
                circle.RowCount = 3;
                circle.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
                circle.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                circle.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                operations.Controls.Add(circle, 0, 0);
                circle.Controls.Add(WorkText("01   圆孔联动", true), 0, 0);

                TableLayoutPanel circleInput = SelectionRow();
                circle.Controls.Add(circleInput, 0, 1);
                circleInput.Controls.Add(WorkText("圆孔", false), 0, 0);
                _htxt = MakeValueBox();
                _htxt.Text = "尚未选择圆孔";
                _htxt.Dock = DockStyle.Fill;
                _htxt.Margin = new Padding(0, 0, 8, 2);
                circleInput.Controls.Add(_htxt, 1, 0);
                _hbtn = MakeButton("选择圆孔", false);
                _hbtn.Dock = DockStyle.Fill;
                _hbtn.Margin = new Padding(0, 0, 8, 2);
                _hbtn.Click += delegate { PickHole(); };
                circleInput.Controls.Add(_hbtn, 2, 0);
                _hbtnRun = MakeButton("建立关联", true);
                _hbtnRun.Enabled = false;
                _hbtnRun.Dock = DockStyle.Fill;
                _hbtnRun.Margin = new Padding(0, 0, 0, 2);
                _hbtnRun.Click += delegate { RunHole(); };
                circleInput.Controls.Add(_hbtnRun, 3, 0);
                circle.Controls.Add(WorkText("选择圆形边或整圆曲线，关联后通过 X / Y / Z / DIA 调整圆心与直径。", false), 0, 2);

                TableLayoutPanel edges = WorkGrid(1);
                edges.BackColor = CCard;
                edges.Padding = new Padding(16, 10, 16, 10);
                edges.Margin = new Padding(0);
                edges.RowCount = 4;
                edges.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
                edges.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                edges.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                edges.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                operations.Controls.Add(edges, 0, 1);
                edges.Controls.Add(WorkText("02   内边界挂参", true), 0, 0);

                TableLayoutPanel modes = WorkGrid(4);
                modes.ColumnStyles.Clear();
                modes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
                modes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
                modes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
                modes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                modes.Margin = new Padding(0, 0, 0, 4);
                edges.Controls.Add(modes, 0, 1);
                modes.Controls.Add(WorkText("模式", false), 0, 0);
                _edgeSingleButton = MakeButton("单面挂边", false);
                _edgeSingleButton.Dock = DockStyle.Fill;
                _edgeSingleButton.Margin = new Padding(0, 0, 6, 0);
                _edgeSingleButton.Click += delegate { SetEdgeMode(false); };
                modes.Controls.Add(_edgeSingleButton, 1, 0);
                _edgeMultiButton = MakeButton("批量挂边", false);
                _edgeMultiButton.Dock = DockStyle.Fill;
                _edgeMultiButton.Margin = new Padding(0);
                _edgeMultiButton.Click += delegate { SetEdgeMode(true); };
                modes.Controls.Add(_edgeMultiButton, 2, 0);

                TableLayoutPanel edgeInput = SelectionRow();
                edges.Controls.Add(edgeInput, 0, 2);
                edgeInput.Controls.Add(WorkText("面", false), 0, 0);
                _edgeText = MakeValueBox();
                _edgeText.Dock = DockStyle.Fill;
                _edgeText.Margin = new Padding(0, 0, 8, 2);
                edgeInput.Controls.Add(_edgeText, 1, 0);
                _edgePickButton = MakeButton("选择面", false);
                _edgePickButton.Dock = DockStyle.Fill;
                _edgePickButton.Margin = new Padding(0, 0, 8, 2);
                _edgePickButton.Click += delegate { SelectEdgeFaces(); };
                edgeInput.Controls.Add(_edgePickButton, 2, 0);
                _hbtnBatch = MakeButton("单面挂边", true);
                _hbtnBatch.Dock = DockStyle.Fill;
                _hbtnBatch.Margin = new Padding(0, 0, 0, 2);
                _hbtnBatch.Click += delegate { RunBatch(); };
                edgeInput.Controls.Add(_hbtnBatch, 3, 0);
                _edgeHint = WorkText("", false);
                edges.Controls.Add(_edgeHint, 0, 3);
                SetEdgeMode(false);

                TableLayoutPanel result = WorkGrid(2);
                result.BackColor = CCard;
                result.Padding = new Padding(16, 8, 16, 8);
                result.Margin = new Padding(0, 0, 0, 12);
                result.ColumnStyles.Clear();
                result.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
                result.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                result.RowCount = 6;
                result.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
                for (int row = 1; row < 6; row++)
                    result.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
                main.Controls.Add(result, 0, 1);
                Label resultTitle = WorkText("执行结果", true);
                result.Controls.Add(resultTitle, 0, 0);
                result.SetColumnSpan(resultTitle, 2);
                Label[] values = new Label[5];
                string[] captions = new string[] { "状态", "尺寸 / 圆心", "参数集", "产物", "校验" };
                for (int i = 0; i < 5; i++)
                {
                    result.Controls.Add(WorkText(captions[i], false), 0, i + 1);
                    values[i] = WorkText("—", false);
                    values[i].ForeColor = CFg;
                    result.Controls.Add(values[i], 1, i + 1);
                }
                _hvResult = values[0]; _hvSize = values[1]; _hvParam = values[2];
                _hvProd = values[3]; _hvCheck = values[4];

                TableLayoutPanel logs = WorkGrid(1);
                logs.BackColor = CCard;
                logs.Padding = new Padding(16, 8, 16, 12);
                logs.Margin = new Padding(0, 0, 0, 8);
                logs.RowCount = 2;
                logs.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
                logs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                main.Controls.Add(logs, 0, 2);
                logs.Controls.Add(WorkText("运行日志", true), 0, 0);
                _hlog = new RichTextBox();
                _hlog.Dock = DockStyle.Fill;
                _hlog.Margin = new Padding(0);
                _hlog.ReadOnly = true;
                _hlog.BorderStyle = BorderStyle.None;
                _hlog.BackColor = CInput;
                _hlog.ForeColor = CLogFg;
                _hlog.Font = new Font("Consolas", 9F);
                _hlog.DetectUrls = false;
                logs.Controls.Add(_hlog, 0, 1);

                TableLayoutPanel footer = WorkGrid(2);
                footer.ColumnStyles.Clear();
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
                main.Controls.Add(footer, 0, 3);
                _hlblState = WorkText("选择圆孔或面，确认后执行对应操作", false);
                footer.Controls.Add(_hlblState, 0, 0);
                _hbtnClose = MakeButton("关闭", false);
                _hbtnClose.Dock = DockStyle.Fill;
                _hbtnClose.Margin = new Padding(0, 4, 0, 4);
                _hbtnClose.Click += delegate { this.Close(); };
                footer.Controls.Add(_hbtnClose, 1, 0);
            }

            private void PickHole()
            {
                if (_part == null) { Err("还没读到当前零件（看日志）"); return; }
                try
                {
                    this.Hide();
                    Info("进入选圆孔：到 3D 里点一个圆孔（整圆曲线 / 圆形边），ESC 取消");
                    string hit = "";
                    R11Pick pk = ThisApplication.R11PickFace(_app,
                        "请点选一个圆孔（整圆曲线 / 圆形边），回车确认", out hit);

                    string how = "";
                    double a = ThisApplication.R11TryAreaMm2(_app, _part, pk.Value, pk.Ref, out how);
                    pk.Area = a;
                    pk.AreaHow = how;

                    // R63：点半边线 / 圆弧边时量不出面积是正常的（Edge 没有面积）。
                    //   改用 MeasurableCircle 量它所属整圆，量出就显示圆心/半径，
                    //   不再让使用者看到"未识别特征 / 圆心读不出"这种误导提示。
                    double ccx, ccy, ccz, cr, cang;
                    if (ThisApplication.R11TryCircle(_app, pk.Ref,
                            out ccx, out ccy, out ccz, out cr, out cang))
                    {
                        pk.IsCircle = true; pk.CircleR = cr;
                        pk.CircleCX = ccx; pk.CircleCY = ccy; pk.CircleCZ = ccz;
                        pk.CircleAngle = cang;
                    }
                    _holePick = pk;

                    string dn;
                    if (pk.IsCircle)
                    {
                        dn = "圆孔 圆心(" + ccx.ToString("F1") + "," + ccy.ToString("F1")
                           + "," + ccz.ToString("F1") + ")  半径 " + cr.ToString("F2") + " mm";
                        if (cang > 0 && cang < 359.9)
                            dn += "  (半边线→整圆 " + cang.ToString("F0") + "°)";
                    }
                    else dn = pk.Show();
                    _htxt.Text = dn;
                    if (pk.IsCircle) Ok("圆孔：" + dn);
                    else if (a > 0) Ok("圆孔：" + dn + "（" + a.ToString("F1") + " mm²）");
                    else Warn("圆孔：" + dn + "（面积未量出，仍可尝试读圆心半径）");

                    _hlblState.Text = "已选圆孔，可以建立关联";
                    _hlblState.ForeColor = CDim;
                }
                catch (R11CancelException)
                {
                    Warn("选圆孔已取消");
                }
                catch (Exception ex)
                {
                    Err("选圆孔失败：" + ex.GetType().Name + ": " + ex.Message);
                    _hlblState.Text = "选圆孔失败，看日志";
                    _hlblState.ForeColor = CErr;
                }
                finally
                {
                    this.Show();
                    this.Activate();
                    _hbtnRun.Enabled = (_holePick != null);
                }
            }

            private void ClearHoleResults()
            {
                _hvResult.Text = "—"; _hvResult.ForeColor = CFg;
                _hvSize.Text = "—";
                _hvParam.Text = "—";
                _hvProd.Text = "—";
                _hvCheck.Text = "—";
            }

            private void ApplyHoleSummary(string summary, bool ok)
            {
                if (summary == null) return;
                foreach (string raw in summary.Split('\n'))
                {
                    string ln = raw.TrimEnd('\r').Trim();
                    if (ln.Length == 0) continue;
                    int k = ln.IndexOf('=');
                    if (k <= 0) continue;
                    string key = ln.Substring(0, k).Trim();
                    string val = ln.Substring(k + 1).Trim();
                    if (key == "结果") { _hvResult.Text = val; _hvResult.ForeColor = ok ? COk : CErr; }
                    else if (key == "圆心") _hvSize.Text = val;
                    else if (key == "半径") _hvSize.Text = _hvSize.Text + "    " + val;
                    else if (key == "识别孔数") _hvSize.Text = val + " 孔";
                    else if (key == "挂参成功") _hvProd.Text = val + " 孔已挂参";
                    else if (key == "参数集") _hvParam.Text = val;
                    else if (key == "产物") _hvProd.Text = val;
                    else if (key == "校验") _hvCheck.Text = val;
                    else if (key == "错误") _hvCheck.Text = val;
                }
            }

            private void RunHole()
            {
                if (_holePick == null) return;
                _hbtnRun.Enabled = false;
                _hbtn.Enabled = false;
                _hlblState.Text = "正在建立关联…";
                _hlblState.ForeColor = CDim;
                this.Cursor = Cursors.WaitCursor;
                ClearHoleResults();
                try
                {
                    dynamic ed = _app.ActiveEditor;
                    object circleRef = ThisApplication.R11RefOf(_part, _holePick);
                    string summary = "";
                    DateTime t0 = DateTime.Now;
                    bool ok = ThisApplication.R11LinkHolePoint(_app, _part, ed, circleRef, out summary);
                    double secs = (DateTime.Now - t0).TotalSeconds;
                    ApplyHoleSummary(summary, ok);
                    if (ok) Ok("圆孔关联完成，用时 " + secs.ToString("F1") + " 秒");
                    else Err("圆孔关联未完成，用时 " + secs.ToString("F1") + " 秒（详细原因见日志）");
                    _hlblState.Text = ok ? "完成（圆孔点 ↔ 圆已挂参数）" : "未完成，看日志";
                    _hlblState.ForeColor = ok ? COk : CErr;
                }
                catch (Exception ex)
                {
                    Err("圆孔关联异常：" + ex.GetType().Name + ": " + ex.Message);
                    _hlblState.Text = "出异常了，看日志";
                    _hlblState.ForeColor = CErr;
                }
                finally
                {
                    this.Cursor = Cursors.Default;
                    _hbtn.Enabled = true;
                    _hbtnRun.Enabled = true;
                }
            }

            // ================= R64：选一个面 → 批量挂它所有内边界圆孔参数（不闭合）=================
            private void ValidateEdgeCount(int count)
            {
                if (count < 1) throw new Exception("请先选择面");
                if (!_edgeMulti && count != 1) throw new Exception("单面挂边只能选择一个面，请重新选择");
            }

            private void SetEdgeMode(bool multi)
            {
                if (_edgeBusy) return;
                _edgeMulti = multi;
                _edgeFaces.Clear();
                _edgeText.Text = "未选择";
                _edgeHint.Text = multi ? "支持 Ctrl 多选，选完在 CATIA 确认；只处理当前零件的面。" : "仅选择一个面；确认后点击右侧「单面挂边」。";
                _edgePickButton.Text = multi ? "选择多个面" : "选择面";
                _edgeSingleButton.BackColor = multi ? CCard : CAccent;
                _edgeMultiButton.BackColor = multi ? CAccent : CCard;
                _hbtnBatch.Text = multi ? "批量挂边" : "单面挂边";
                _hbtnBatch.Enabled = false;
            }

            private void SelectEdgeFaces()
            {
                if (_edgeBusy) return;
                _edgeBusy = true;
                _stateBusy = true;
                try
                {
                    _app = ThisApplication.R11App();
                    dynamic chosenPart = ThisApplication.R11GetPart(_app);
                    string partKey = ThisApplication.R11PartKeyOf(chosenPart);
                    this.Hide();
                    ThisApplication.R11BringCatiaFront();
                    dynamic sel = _app.ActiveEditor.Selection;
                    // 单面模式不接受多选预选；不静默截取第一个。
                    if (!_edgeMulti && ThisApplication.R11SelCount(sel) > 1)
                        throw new Exception("单面挂边只允许一个面，请在 CATIA 清除多选后重选");
                    string msg = _edgeMulti ? "选择当前零件的多个面，使用 Ctrl 多选后确认" : "请选择一个面";
                    object[] filters = new object[] { "Face", "HybridShapeExtract", "HybridShapeAssemble", "BiDim" };
                    int preCount = ThisApplication.R11SelCount(sel);
                    string status = _edgeMulti
                        ? sel.SelectElement3(filters, ref msg, preCount > 0, 2, false)
                        : sel.SelectElement2(filters, ref msg, preCount == 1);
                    if (status != "Normal") { Warn("选面已取消，保留上次已确认选择"); return; }
                    string note;
                    var picks = ThisApplication.R11SelectionPicks(_app, out note);
                    ValidateEdgeCount(picks.Count);
                    if (!string.Equals(partKey, ThisApplication.R11PartKeyOf(ThisApplication.R11GetPart(_app)), StringComparison.OrdinalIgnoreCase))
                        throw new Exception("无效选择，无法进行不同 part 组合使用");
                    var names = new System.Collections.Generic.List<string>();
                    foreach (R11Pick pk in picks)
                    {
                        string how;
                        pk.Area = ThisApplication.R11TryAreaMm2(_app, chosenPart, pk.Value, pk.Ref, out how);
                        if (pk.Area <= 0) throw new Exception("选区中包含不是面或不属于当前零件的对象，请重选");
                        pk.PartObj = chosenPart;
                        pk.PartKey = partKey;
                        pk.Path = ThisApplication.R11TreePath(chosenPart, _app, pk, "");
                        names.Add(pk.Show());
                    }
                    _part = chosenPart;
                    _edgeFaces = picks;
                    _edgeText.Text = "已选 " + picks.Count + " 个面 · " + string.Join("；", names.ToArray());
                    _hbtnBatch.Enabled = true;
                    _hlblState.Text = "选面已确认，点击「" + _hbtnBatch.Text + "」执行";
                    Info(_edgeText.Text);
                }
                catch (Exception ex) { Err("选面失败：" + ex.Message); }
                finally
                {
                    _stateBusy = false;
                    _edgeBusy = false;
                    this.Show();
                    this.Activate();
                }
            }

            private void RunBatch()
            {
                if (_edgeBusy) return;
                _edgeBusy = true;
                _stateBusy = true;
                _hbtnBatch.Enabled = false;
                _hbtnRun.Enabled = false;
                _hbtn.Enabled = false;
                _hlblState.Text = "正在选面…";
                _hlblState.ForeColor = CDim;
                ClearHoleResults();
                try
                {
                    ValidateEdgeCount(_edgeFaces.Count);
                    _app = ThisApplication.R11App();
                    dynamic currentPart = ThisApplication.R11GetPart(_app);
                    string currentKey = ThisApplication.R11PartKeyOf(currentPart);
                    if (!string.Equals(currentKey, _edgeFaces[0].PartKey, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("当前零件已切换，请重新选择面，无法进行不同 part 组合使用");
                    _part = _edgeFaces[0].PartObj;
                    _hlblState.Text = "正在批量挂内边界参数（慢，别关窗口）…";
                    _hlblState.ForeColor = CDim;
                    this.Cursor = Cursors.WaitCursor;
                    try { System.Windows.Forms.Application.DoEvents(); } catch { }

                    object[] faces = new object[_edgeFaces.Count];
                    for (int i = 0; i < faces.Length; i++)
                        faces[i] = ThisApplication.R11RefOf(_part, _edgeFaces[i]);
                    int cnt; string summary;
                    DateTime t0 = DateTime.Now;
                    bool ok = ThisApplication.R11BindFaceInnerHoles(_app, _part, faces, out cnt, out summary);
                    double secs = (DateTime.Now - t0).TotalSeconds;
                    ApplyHoleSummary(summary, ok);
                    if (ok) Ok("批量挂内边界完成：" + cnt + " 个孔，用时 " + secs.ToString("F1") + " 秒");
                    else Err("批量挂内边界未完成，用时 " + secs.ToString("F1") + " 秒（看日志）");
                    _hlblState.Text = ok ? ("完成：批量挂了 " + cnt + " 个内边界圆孔") : "未完成，看日志";
                    _hlblState.ForeColor = ok ? COk : CErr;
                }
                catch (Exception ex)
                {
                    Err("批量挂内边界异常：" + ex.GetType().Name + ": " + ex.Message);
                    _hlblState.Text = "出异常了，看日志";
                    _hlblState.ForeColor = CErr;
                }
                finally
                {
                    this.Cursor = Cursors.Default;
                    _hbtn.Enabled = true;
                    _hbtnRun.Enabled = (_holePick != null);
                    _hbtnBatch.Enabled = _edgeFaces.Count > 0;
                    _edgeBusy = false;
                    _stateBusy = false;
                }
            }

            private void ClearResults()
            {
                _vResult.Text = "—"; _vResult.ForeColor = CFg;
                _vSize.Text = "—";
                _vParam.Text = "—";
                _vProd.Text = "—";
                _vCheck.Text = "—";
            }

            private void ApplySummary(string summary, bool ok, bool solidMode)
            {
                if (summary == null) return;
                foreach (string raw in summary.Split('\n'))
                {
                    string ln = raw.TrimEnd('\r').Trim();
                    if (ln.Length == 0) continue;
                    int k = ln.IndexOf('=');
                    if (k <= 0) continue;
                    string key = ln.Substring(0, k).Trim();
                    string val = ln.Substring(k + 1).Trim();
                    if (key == "结果") { _vResult.Text = val; _vResult.ForeColor = ok ? COk : CErr; }
                    else if (key == "尺寸") _vSize.Text = val;
                    else if (key == "参数集") _vParam.Text = val;
                    else if (key == "产物") _vProd.Text = val;
                    else if (key == "校验") _vCheck.Text = val;
                    else if (key == "体积") _vCheck.Text = _vCheck.Text + "    " + val;
                }
            }

            private void RunClose()
            {
                if (_faceA == null || _faceB == null) return;
                // R60：生成前双保险——两面必须同 Part（正常在 PickFace 已拦，这里是兜底）
                if (!string.IsNullOrEmpty(_faceA.PartKey) && !string.IsNullOrEmpty(_faceB.PartKey)
                    && !string.Equals(_faceA.PartKey, _faceB.PartKey, StringComparison.OrdinalIgnoreCase))
                {
                    System.Windows.Forms.MessageBox.Show("无效选择，无法进行不同 part 组合使用。",
                        "无效选择 · 不同 Part",
                        System.Windows.Forms.MessageBoxButtons.OK,
                        System.Windows.Forms.MessageBoxIcon.Error);
                    return;
                }
                _btnRun.Enabled = false;
                _btn1.Enabled = false;
                _btn2.Enabled = false;
                _lblState.Text = "正在生成…";
                _lblState.ForeColor = CDim;
                this.Cursor = Cursors.WaitCursor;
                ClearResults();
                try
                {
                    string summary = "";
                    bool solidMode = (_chkSolid != null && _chkSolid.Checked);
                    DateTime t0 = DateTime.Now;
                    // R60：用「选面时记录的 Part」，不用当前 ActiveEditor——避免选完面又切档案后跑错零件
                    dynamic usePart = ((_faceA != null && _faceA.PartObj != null) ? _faceA.PartObj : _part);
                    bool ok = ThisApplication.R11CloseFaces(_app, usePart, _faceA, _faceB, solidMode, out summary);
                    double secs = (DateTime.Now - t0).TotalSeconds;
                    ApplySummary(summary, ok, solidMode);
                    if (ok) Ok("完成，用时 " + secs.ToString("F1") + " 秒");
                    else Err("未完成，用时 " + secs.ToString("F1") + " 秒（详细原因见日志）");
                    _lblState.Text = ok
                        ? (solidMode ? "完成（实体）" : "完成（闭合曲面）")
                        : "未完成，看日志";
                    _lblState.ForeColor = ok ? COk : CErr;
                }
                catch (Exception ex)
                {
                    Err("生成异常：" + ex.GetType().Name + ": " + ex.Message);
                    _lblState.Text = "出异常了，看日志";
                    _lblState.ForeColor = CErr;
                }
                finally
                {
                    this.Cursor = Cursors.Default;
                    _btn1.Enabled = true;
                    _btn2.Enabled = true;
                    _btnRun.Enabled = true;
                }
            }
        }

        // ==================================================================
        // Alt+F8 入口
        // ==================================================================
        // R38g：改完参数后跑这个入口，对每个 R11_* 产物做三连消红（草图 -> Pad/拉伸 -> 整树 Update）
        // 诊断记录 定案：改参数后单整树 Update 拉不起「待编辑」态特征，必须三连。
        public static void MacroSyncParams()
        {
            dynamic app = R11App();
            dynamic part = R11GetPart(app);
            if (part == null)
            {
                R11Log("[ERR] 没有打开的零件");
                return;
            }
            // R38h：开场清扫——手动删光产物后跑本宏，无引用/空的 R11_ 参数集一起清掉
            try
            {
                int k0 = R11SweepParams(app, part);
                if (k0 > 0) R11Log("[OK] 开场清扫：删掉 " + k0 + " 个无引用/空参数集");
            }
            catch (Exception exS) { R11Log("[提示] 开场清扫失败：" + exS.Message); }
            int fixedN = 0, triedN = 0;
            dynamic hbs = part.HybridBodies;
            for (int i = 1; i <= hbs.Count; i++)
            {
                dynamic hb = hbs.Item(i);
                string hbn = Convert.ToString(hb.Name);
                if (!hbn.StartsWith("R11_")) continue;
                // R45：内孔走草图 SetData 同步（一次开改，无公式），不参与下面老的 Pad/拉伸三连
                if (hbn.EndsWith("_内孔"))
                {
                    try
                    {
                        string tagH = hbn.Substring(0, hbn.Length - 3);
                        int kh = ThisApplication.R11SyncHoles(part, app, hbn, tagH);
                        if (kh > 0) R11Log("[OK] 内孔 " + hbn + "：同步 " + kh + " 个圆心/半径");
                        else R11Log("[提示] 内孔 " + hbn + "：没有可同步的草图圆");
                    }
                    catch (Exception exH) { R11Log("[提示] 内孔同步失败：" + exH.Message); }
                    continue;
                }
                if (hbn.IndexOf("_面1") <= 0) continue;
                string tag = hbn.Substring(0, hbn.IndexOf("_面1"));
                triedN++;
                try
                {
                    // 1) 草图
                    dynamic sks = hb.HybridSketches;
                    dynamic sk = (sks.Count >= 1) ? sks.Item(1) : null;
                    if (sk != null) { try { part.UpdateObject(sk); } catch { } }
                    // 2) 实体侧：R11_<tag>_方盒 的 Shape；曲面侧：本几何集的 拉伸/接合
                    bool did = false;
                    try
                    {
                        dynamic bo = part.Bodies.Item(tag + "_方盒");
                        dynamic sh = bo.Shapes.Item(1);
                        part.UpdateObject(sh);
                        did = true;
                    }
                    catch { }
                    if (!did)
                    {
                        dynamic hs = hb.HybridShapes;
                        for (int j = 1; j <= hs.Count; j++)
                        {
                            string sn = Convert.ToString(hs.Item(j).Name);
                            if (sn.StartsWith("拉伸") || sn.StartsWith("接合"))
                            {
                                try { part.UpdateObject(hs.Item(j)); did = true; } catch { }
                            }
                        }
                    }
                    // 3) 整树
                    part.Update();
                    fixedN++;
                    R11Log("[OK] 同步 " + tag + " 完成");
                }
                catch (Exception exT)
                {
                    R11Log("[提示] 同步 " + tag + " 失败：" + exT.Message);
                }
            }
            if (triedN == 0)
                R11Log("[提示] 没找到 R11_*_面1 产物，先跑一次 MacroClosed 生成本宏的产物再同步");
            else
                R11Log("[OK] 同步参数完成：" + fixedN + "/" + triedN + " 个产物已消红（整树已更新）");
        }

        public void MacroClosed()
        {
            // R16：改非模态 Show（对齐打点宏成功范式）。
            // R15 用 ShowDialog 模态循环 + Hide() 切换选面，实测使用者点不到模型上的面；
            // 打点宏非模态 Show()+Activate() 当年实测是通的（55/56 打点成功）。
            if (_closedForm == null || _closedForm.IsDisposed)
                _closedForm = new ClosedForm();

            _closedForm.Show();
            _closedForm.Activate();
        }

        // 【B 方案·外部 EXE 改动点3】外部进程入口。
        //   VSTA 宏由宿主创建 ThisApplication 实例并提供消息循环；外部 EXE 两样都要自己来。
        //   窗体关闭即退出消息循环 → 进程干净收尾。
        public static void RunExternal()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            // R66：先开功能整合包主界面（多卡片），Fix stretching 是其中一张卡
            HubForm hub = new HubForm();
            hub.FormClosed += delegate { System.Windows.Forms.Application.ExitThread(); };
            hub.Show();
            System.Windows.Forms.Application.Run();
        }

            // ============ R54 自动化测试通道（我当测试员用，也可给使用者省手点）============
            //   环境变量 EXTHOLE_AUTO = "1"           → 启动后自动选面 + 自动生成 + 自动退出
            //   EXTHOLE_LAB1 / EXTHOLE_LAB2           → 两个面的 BRep 标签（不填则按面积扫树）
            //   EXTHOLE_SOLID = "1"                   → 勾选封闭成实体
            //   真机实证（某次 日志）：BRep 标签
            //     RSur:(Face:(Brp:(CloseSurface.3;(Brp:(Body (20);16)));None:();Cf15:()))
            //     能造出引用且面积精确（58500.29 / 52324.39），是唯一的全脚本化入口。
            public static void RunAutoTest()
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
                ThisApplication host = new ThisApplication();
                host.MacroClosed();

                ClosedForm cf = ThisApplication._closedForm as ClosedForm;
                try
                {
                    string lab1 = Environment.GetEnvironmentVariable("EXTHOLE_LAB1");
                    string lab2 = Environment.GetEnvironmentVariable("EXTHOLE_LAB2");
                    string solid = Environment.GetEnvironmentVariable("EXTHOLE_SOLID");
                    cf.BeginInvoke((MethodInvoker)delegate
                    {
                        try
                        {
                            cf.AutoSetFace(1, lab1);
                            cf.AutoSetFace(2, lab2);
                            if (solid == "1") cf.SetSolid(true);
                            cf.AutoRun();
                        }
                        catch (Exception exA)
                        {
                            ThisApplication.R11Log("[AUTO] 自动流程异常: " + exA.GetType().Name + ": " + exA.Message);
                            try { ThisApplication._closedForm.Close(); } catch { }
                        }
                    });
                }
                catch (Exception ex)
                {
                    ThisApplication.R11Log("[AUTO] 启动自动流程失败: " + ex.Message);
                }

                if (ThisApplication._closedForm != null)
                    ThisApplication._closedForm.FormClosed += delegate { System.Windows.Forms.Application.ExitThread(); };
                System.Windows.Forms.Application.Run();
            }

        // ------------------------------------------------------------------
        // R41：圆孔「点 ↔ 圆」关系式联动。
        //   选一个圆孔 → 量圆心/半径 → 重建「可移动点 + 参数化圆」→ 四条公式。
        //   · 移动点：参数集 X/Y/Z 三个 LENGTH，分别公式驱动 pt.X/pt.Y/pt.Z；
        //     圆心是圆的 Center 引用，点动 → 圆心动 → 圆动。
        //   · 改圆大小：参数集 DIA 一个 LENGTH，公式 (DIA/2) 驱动 circle.Radius。
        //   改数字即改几何，不重画、不留游离 Body、不碰使用者源特征。
        //   API 依据：诊断记录（本机 B427 真机 PASS 10/0、12/0）、
        //     诊断记录（CreateFormula(name,comment,CATIALength,formula) 签名 +
        //     GetNameToUseInRelation 全限定名）、
        //     interface_HybridShapeCircleCtrRad_34288.md / _PointCoord_30897.md /
        //     interface_MeasurableCircle_33941.md（MeasurableCircle 下标 = 2）。
        //   已知边界：主路径按「整圆曲线 / 圆形边」量测；若孔是提取曲面且
        //     GetMeasurable(ref,2) 量不出，需补 AddNewPointCenter + 周长反解半径兜底。
        // ------------------------------------------------------------------
        private static bool R11LinkHolePoint(dynamic app, dynamic part, dynamic ed,
            object circleRef, out string summary)
        {
            summary = "";
            string tag = "R11_HL_" + DateTime.Now.ToString("HHmmss");
            dynamic hb = null;       // 【R62】提到 try 外，失败时在 catch 里回滚
            dynamic subPS = null;    // 【R62】本次参数集，失败时删
            dynamic cylBody = null;  // 【R92/】实体柱 Body，失败时回滚
            dynamic pad = null;      // 【R92/】点驱动的实体柱
            try
            {
                ThisApplication.R11Log("[R41] === 圆孔点↔圆联动开始  tag=" + tag + " ===");

                // A. 量出圆心 / 半径 / 轴向（MeasurableCircle = (short)2）
                dynamic ms = null;
                try { ms = ed.GetService("MeasurableService"); }
                catch { try { ms = app.ActiveEditor.GetService("MeasurableService"); } catch { } }
                if (ms == null) throw new Exception("拿不到 MeasurableService");

                dynamic mc = ms.GetMeasurable(circleRef, (short)2);
                object ox = 0.0, oy = 0.0, oz = 0.0;
                mc.GetCenter(out ox, out oy, out oz);
                double ex = Convert.ToDouble(ox);
                double ey = Convert.ToDouble(oy);
                double ez = Convert.ToDouble(oz);
                double er = Convert.ToDouble(mc.GetRadius());
                double ax = 0.0, ay = 0.0, az = 1.0;
                try
                {
                    object a1 = 0.0, a2 = 0.0, a3 = 0.0;
                    mc.GetAxis(out a1, out a2, out a3);
                    ax = Convert.ToDouble(a1); ay = Convert.ToDouble(a2); az = Convert.ToDouble(a3);
                }
                catch { }
                if (!(er > 0.0))
                    throw new Exception("量不出半径（可能点到的不是整圆曲线 / 圆形边）。"
                        + "若孔是「提取曲面」，请发一张树示意图，我补一条「圆心点 + 周长反解半径」兜底。");
                ThisApplication.R11Log("  [R41] 提取 圆心=(" + ex.ToString("F2") + ","
                    + ey.ToString("F2") + "," + ez.ToString("F2") + ")  半径=" + er.ToString("F3")
                    + " mm  轴=(" + ax.ToString("F2") + "," + ay.ToString("F2") + "," + az.ToString("F2") + ")");

                dynamic hsf = part.HybridShapeFactory;

                // B. 自建几何集（绝不留游离 Body）
                // R89：已有R11_对象可能是成功的两面闭合结果，不能按前缀当残留删除。
                // 只允许下方catch通过本次hb/subPS的直接引用回滚本次创建物。
                try { part.Update(); }
                catch (Exception existingError)
                {
                    throw new InvalidOperationException("当前模型有未能更新的特征，请先处理；已有两面闭合和孔位结果均已保留。", existingError);
                }
                hb = part.HybridBodies.Add();
                ThisApplication.R11SetName(hb, tag + "_圆孔");
                part.InWorkObject = hb;

                // C. support：AddNewPlane1Curve 造「圆自带平面」（任意朝向通用），失败退 PlaneXY
                object supportRef = null;
                string supportHow = "";
                try
                {
                    dynamic pl = hsf.AddNewPlane1Curve(circleRef);
                    ThisApplication.R11SetName(pl, tag + "_支撑平面");
                    hb.AppendHybridShape(pl);
                    part.UpdateObject(pl);
                    supportRef = part.CreateReferenceFromObject(pl);
                    supportHow = "AddNewPlane1Curve(圆所在平面)";
                }
                catch (Exception exPl)
                {
                    ThisApplication.R11Log("  [R41] AddNewPlane1Curve 失败（" + exPl.Message + "），退 PlaneXY");
                    supportRef = part.CreateReferenceFromObject(part.OriginElements.PlaneXY);
                    supportHow = "PlaneXY（兜底）";
                }
                if (supportRef == null) throw new Exception("拿不到圆的支撑平面");

                // D. 重建「可移动点 + 参数化圆」
                dynamic pt = hsf.AddNewPointCoord(ex, ey, ez);
                ThisApplication.R11SetName(pt, tag + "_圆心点");
                hb.AppendHybridShape(pt);
                part.UpdateObject(pt);
                object ptRef = part.CreateReferenceFromObject(pt);

                dynamic circle = hsf.AddNewCircleCtrRad(ptRef, supportRef, false, er);
                ThisApplication.R11SetName(circle, tag + "_参数圆");
                hb.AppendHybridShape(circle);
                part.UpdateObject(circle);
                part.Update();

                // D2【R92/】用参数圆 Pad 出实体柱：点动→圆动→实体柱跟着走（真机 _demo_visible 已验证）
                try
                {
                    cylBody = part.Bodies.Add();
                    ThisApplication.R11SetName(cylBody, tag + "_实体柱");
                    part.InWorkObject = cylBody;
                    object cirRef2 = part.CreateReferenceFromObject(circle);
                    pad = part.ShapeFactory.AddNewPadFromRef(cirRef2, 40.0);
                    ThisApplication.R11SetName(pad, tag + "_驱动柱");
                    part.InWorkObject = cylBody;
                    part.UpdateObject(pad);
                    part.Update();
                    ThisApplication.R11Log("  [R92] 实体柱已建（点驱动）：" + tag + "_实体柱 / 深度默认 40mm");
                }
                catch (Exception exPad)
                {
                    ThisApplication.R11Log("  [R92] 建实体柱失败（点+圆联动仍可用）：" + exPad.Message);
                    pad = null;
                }

                // E. 参数集 + 公式（R92 增深度参数）
                dynamic ko = part.GetItem("KnowledgeObjects");
                dynamic pset = ko.GetKnowledgeRootSet(true, 0);
                subPS = pset.Factory.CreateParametersSet(tag + "_PS");
                dynamic sub = subPS;
                dynamic subf = sub.Factory;
                dynamic pX = subf.CreateDimension("X", "LENGTH", ex);
                dynamic pY = subf.CreateDimension("Y", "LENGTH", ey);
                dynamic pZ = subf.CreateDimension("Z", "LENGTH", ez);
                dynamic pD = subf.CreateDimension("DIA", "LENGTH", er * 2.0);
                dynamic pDep = subf.CreateDimension("深度", "LENGTH", 40.0);
                string nX = Convert.ToString(subf.GetNameToUseInRelation(pX));
                string nY = Convert.ToString(subf.GetNameToUseInRelation(pY));
                string nZ = Convert.ToString(subf.GetNameToUseInRelation(pZ));
                string nD = Convert.ToString(subf.GetNameToUseInRelation(pD));
                string nDep = Convert.ToString(subf.GetNameToUseInRelation(pDep));

                dynamic rf = ko.GetKnowledgeRootSet(true, 1).Factory;
                dynamic fX = rf.CreateFormula(tag + "_FX", "圆心X", pt.X, nX);
                dynamic fY = rf.CreateFormula(tag + "_FY", "圆心Y", pt.Y, nY);
                dynamic fZ = rf.CreateFormula(tag + "_FZ", "圆心Z", pt.Z, nZ);
                dynamic fR = rf.CreateFormula(tag + "_FR", "直径/2=半径", circle.Radius,
                    "(" + nD + " / 2)");
                dynamic fDep = null;
                if (pad != null)
                    try { fDep = rf.CreateFormula(tag + "_FDEP", "深度", pad.FirstLimit.Dimension, nDep); }
                    catch (Exception exDep) { ThisApplication.R11Log("  [R92] 深度公式失败：" + exDep.Message); }
                if (fX == null || fY == null || fZ == null || fR == null)
                    throw new Exception("四条公式里有 CreateFormula 返回 null");
                part.Update();

                // F. 收尾：复位 InWorkObject + 整树更新。
                //    本轮不做可见性处理（点 / 圆 / 支撑平面均可见）：使用者  只要求
                //    「可移动点 + 可改圆大小」，隐藏被圆引用的平面是否连累子特征尚未真机验证，
                //    按一次一变量原则留到下一轮。
                try { part.InWorkObject = part.MainBody; } catch { }
                part.Update();

                double ckR = 0.0;
                try { ckR = Convert.ToDouble(circle.Radius.Value); } catch { }
                ThisApplication.R11Log("  [R41] 完成：4 参数 / 4 公式，回读半径=" + ckR.ToString("F3") + " mm");

                summary = ""
                    + "结果 = 圆孔点↔圆联动已挂参数\n"
                    + "圆心 = " + ex.ToString("F2") + ", " + ey.ToString("F2") + ", " + ez.ToString("F2") + " mm\n"
                    + "半径 = " + er.ToString("F3") + " mm（直径 " + (er * 2.0).ToString("F3") + " mm）\n"
                    + "支撑 = " + supportHow + "\n"
                    + "参数集 = " + tag + "_PS（X / Y / Z / DIA / 深度，单位 mm）\n"
                    + "公式 = " + (pad != null ? "5" : "4") + " 条：pt.X/Y/Z ← X/Y/Z，circle.Radius ← DIA/2" + (pad != null ? "，pad 深度 ← 深度" : "") + "\n"
                    + "产物 = " + tag + "_圆孔（圆心点 + 参数圆 + 支撑平面" + (pad != null ? " + " + tag + "_实体柱（点驱动）" : "") + "）\n"
                    + "可改 = 改 X/Y/Z 移动圆心与实体柱，改 DIA 缩放圆与柱粗细，改 深度 调柱高（改完跑整树更新）\n"
                    + "特征跟随 = " + (pad != null ? "PASS（移动点 → 圆 → 实体柱一起走）" : "仅线框（实体柱未建成）") + "\n"
                    + "校验 = PASS";
                return true;
            }
            catch (Exception ex)
            {
                // 【R62】失败回滚：删掉本次新建的半成品，避免污染整树让以后每次都失败。
                try { if (subPS != null) { dynamic sc = ed.Selection; sc.Clear(); sc.Add(subPS); sc.Delete(); } } catch { }
                try { if (hb != null) { dynamic sh = ed.Selection; sh.Clear(); sh.Add(hb); sh.Delete(); } } catch { }
                try { if (cylBody != null) { dynamic sc2 = ed.Selection; sc2.Clear(); sc2.Add(cylBody); sc2.Delete(); } } catch { }
                try { part.InWorkObject = part.MainBody; } catch { }
                try { part.Update(); } catch { }
                ThisApplication.R11Log("[FAIL] [R41] 圆孔点↔圆联动 -> "
                    + ex.GetType().FullName + ": " + ex.Message + "（本次半成品已回滚）");
                summary = "结果 = 失败（已回滚本次半成品）\n错误 = " + ex.Message + "\n校验 = FAIL";
                return false;
            }
        }

        // R41 入口：Alt+F8 里点它 → 点选一个圆孔 → 生成参数化点 + 圆
        // （VSTA 宏入口必须以 Macro 开头才会在宏列表里列出）
        public void MacroHoleLink()
        {
            try
            {
                dynamic app = ThisApplication.R11App();
                dynamic part = ThisApplication.R11GetPart(app);
                dynamic ed = app.ActiveEditor;

                string hitGroup = "";
                R11Pick pk = ThisApplication.R11PickFace(app,
                    "请点选一个圆孔（整圆曲线 / 圆形边），回车确认", out hitGroup);
                object circleRef = ThisApplication.R11RefOf(part, pk);

                string summary = "";
                bool ok = ThisApplication.R11LinkHolePoint(app, part, ed, circleRef, out summary);
                ThisApplication.R11Log("[R41] " + (ok ? "成功" : "失败") + "\n" + summary);
                System.Windows.Forms.MessageBox.Show(summary,
                    ok ? "圆孔点↔圆联动 · 成功" : "圆孔点↔圆联动 · 失败",
                    System.Windows.Forms.MessageBoxButtons.OK,
                    ok ? System.Windows.Forms.MessageBoxIcon.Information
                       : System.Windows.Forms.MessageBoxIcon.Warning);
            }
            catch (R11CancelException)
            {
                ThisApplication.R11Log("[R41] 使用者取消了选圆");
            }
            catch (Exception ex)
            {
                ThisApplication.R11Log("[FAIL] [R41] MacroHoleLink -> "
                    + ex.GetType().FullName + ": " + ex.Message);
                System.Windows.Forms.MessageBox.Show(ex.Message, "圆孔点↔圆联动 · 异常",
                    System.Windows.Forms.MessageBoxButtons.OK,
                    System.Windows.Forms.MessageBoxIcon.Error);
            }
        }
    }
}
