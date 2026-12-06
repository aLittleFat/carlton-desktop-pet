using System;
using System.Threading;
using System.Windows;

namespace CarltonDesktopPet
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Global\\CarltonDesktopPet_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "卡尔顿桌面宠物已经在运行啦！\n请查看屏幕右下角或系统托盘图标。",
                    "卡尔顿桌面宠物",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            try
            {
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };

                PetManager manager = null;
                app.Startup += (s, e) =>
                {
                    manager = new PetManager();
                };
                app.Exit += (s, e) =>
                {
                    if (manager != null) manager.Dispose();
                };

                app.Run();
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.ReleaseMutex();
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
