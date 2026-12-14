using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using NothingHeadphoneA.Settings;
using NothingHeadphoneA.UI;

namespace NothingHeadphoneA
{
    static class Program
    {
        public static readonly uint WM_SHOW_APP = RegisterWindowMessage("NothingHeadphoneA_ShowWindow_Msg");
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static Mutex _singleInstance;

        [STAThread]
        static void Main(string[] args)
        {
            // Clean up any stale renamed .old instance that might still hold the Mutex or RFCOMM socket
            try
            {
                System.Diagnostics.Process[] oldProcs = System.Diagnostics.Process.GetProcessesByName("NothingHeadphoneA.old");
                for (int i = 0; i < oldProcs.Length; i++)
                {
                    try { oldProcs[i].Kill(); oldProcs[i].WaitForExit(1000); } catch { }
                }
            }
            catch { }

            bool watchMode = false;
            bool startMinimized = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--watch", StringComparison.OrdinalIgnoreCase))
                    watchMode = true;
                else if (args[i].Equals("--minimized", StringComparison.OrdinalIgnoreCase))
                    startMinimized = true;
            }

            bool createdNew;
            _singleInstance = new Mutex(true, "Global\\NothingHeadphoneA_WinControl_Mutex", out createdNew);
            if (!createdNew)
            {
                // If user manually clicked the shortcut while background watcher is running, bring up the UI!
                if (!watchMode && !startMinimized)
                {
                    PostMessage(HWND_BROADCAST, WM_SHOW_APP, IntPtr.Zero, IntPtr.Zero);
                }
                return;
            }

            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            AppSettings settings = AppSettings.Load();
            MainForm form = new MainForm(settings, watchMode);

            if (watchMode || startMinimized)
            {
                IntPtr h = form.Handle;
                form.EnsureInitialized();
                Application.Run();
            }
            else
            {
                Application.Run(form);
            }

            GC.KeepAlive(_singleInstance);
        }
    }
}
