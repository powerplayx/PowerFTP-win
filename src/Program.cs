using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PowerFTP
{
    internal static class Program
    {
        internal static bool RestartRequested;

        [STAThread]
        private static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += OnDomainException;
            DebugLog("Main start");
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                DebugLog("Visual styles configured");
                Ui.InitScale();
                DebugLog("Scale initialized: " + Ui.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnThreadException;
                while (true)
                {
                    DebugLog("Creating MainForm");
                    MainForm form = new MainForm();
                    DebugLog("MainForm created");
                    Application.Run(form);
                    DebugLog("Message loop exited");
                    if (!RestartRequested) break;
                    RestartRequested = false;
                }
            }
            catch (Exception ex)
            {
                DebugLog("FATAL: " + ex.ToString());
                LogFatal(ex);
                try
                {
                    MessageBox.Show("PowerFTP could not start.\n\n" + ex.Message, "PowerFTP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch
                {
                }
                Environment.ExitCode = 1;
            }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            DebugLog("ThreadException: " + e.Exception.ToString());
            LogFatal(e.Exception);
            try
            {
                Form owner = null;
                for (int i = 0; i < Application.OpenForms.Count; i++)
                {
                    Form form = Application.OpenForms[i];
                    if (form != null && form.Visible)
                    {
                        owner = form;
                        break;
                    }
                }
                string message = FtpClientService.DescribeException(e.Exception);
                if (owner != null) Dialogs.Error(owner, "Unexpected error", message);
                else MessageDialog.Show(null, "Unexpected error", message, MessageKind.Error, "Close", null, false);
            }
            catch
            {
            }
        }

        private static void OnDomainException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            DebugLog("DomainException: " + (ex == null ? Convert.ToString(e.ExceptionObject) : ex.ToString()));
            LogFatal(ex);
        }

        private static void DebugLog(string message)
        {
            string path = Environment.GetEnvironmentVariable("POWERFTP_DEBUG_LOG");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void LogFatal(Exception ex)
        {
            try
            {
                string directory = Storage.ResolveDefaultDataDirectory();
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + (ex == null ? "Unknown error" : ex.ToString()) + "\r\n\r\n",
                    new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }
}
