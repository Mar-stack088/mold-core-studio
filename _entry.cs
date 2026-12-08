// =====================================================================

// 外部 EXE 入口（B 方案·改动点4）

//   VSTA 宏由宿主创建 ThisApplication 并跑消息循环；这里自己来。

//   用 .NET Framework 4.8 csc 编译，exe 必须放桌面/正常路径运行。

// =====================================================================

using System;

using System.Windows.Forms;



internal static class EntryPoint

{

    [STAThread]

    private static int Main(string[] args)

    {

        try

        {

            // R54：EXTHOLE_AUTO=1 走无人值守通道（自动选面 → 生成 → 写结果 → 退出），

            //   这是（需求要点）用的入口；正常双击仍走交互界面。

            string auto = Environment.GetEnvironmentVariable("EXTHOLE_AUTO");

            string mode = Environment.GetEnvironmentVariable("EXTHOLE_MODE");

            if (auto == "1" && mode == "holes")

            {

                MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication.RunHolesAutoTest();

                return 0;

            }

            if (auto == "1")

            {

                MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication.RunAutoTest();

                return 0;

            }

            MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication.RunExternal();

            return 0;

        }

        catch (Exception ex)

        {

            MessageBox.Show(

                "外部 EXE 启动失败：\n" + ex.GetType().FullName + "\n" + ex.Message

                + "\n\n请确认：\n1) CATIA/3DEXPERIENCE 已启动并登录\n2) exe 放在桌面等正常路径（非工作区）\n3) 已执行 DSYAdmRegSrv -set CATIA",

                "ExternalHoleParam · 启动异常", MessageBoxButtons.OK, MessageBoxIcon.Error);

            try { System.IO.File.AppendAllText(

                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ExternalHoleParam_startup.log"),

                DateTime.Now + "  " + ex + "\r\n"); } catch { }

            return 1;

        }

    }

}

