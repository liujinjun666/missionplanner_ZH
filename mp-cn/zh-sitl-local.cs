using System;
using System.IO;
using System.Reflection;

namespace ZhSitlLocal
{
    // SITL 仿真离线本地化：官方 exe 一字不动，只在启动时反射设
    // MissionPlanner.GCSViews.SITL.BundledPath 指向本机预置目录。
    // 设了之后 CheckandGetSITLImage() 优先从本地找 ArduCopter/Plane/Rover/Heli，
    // 完全不走 firmware.ardupilot.org 下载；StartSITL 仍在本机 Process.Start。
    public class ZhSitlLocalPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhSitlLocal"; } }
        public override string Version { get { return "1.0"; } }
        public override string Author { get { return "local"; } }

        bool done;

        public override bool Init() { return true; }

        public override bool Loaded()
        {
            loopratehz = 1;
            try { Apply(); } catch { }
            return true;
        }

        void Apply()
        {
            if (done) return;
            string dir = FindLocalDir();
            if (dir == null) return;                 // 未预置文件就不设，避免指向空目录让仿真报错
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = a.GetType("MissionPlanner.GCSViews.SITL", false); }
                catch { }
                if (t != null) break;
            }
            if (t == null) return;
            FieldInfo fi = t.GetField("BundledPath", BindingFlags.Public | BindingFlags.Static);
            if (fi == null) return;
            fi.SetValue(null, dir);
            done = true;
        }

        // 与 MP 的 Settings.GetUserDataDirectory() + "sitl" 对齐，并兼容另外两种常见位置。
        // 必须确认目录里真的有 SITL 可执行文件，才把 BundledPath 指过去。
        string FindLocalDir()
        {
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string[] dirs = new string[]
            {
                Path.Combine(common, "Mission Planner", "sitl"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                             "Mission Planner", "sitl"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                             "Mission Planner", "sitl")
            };
            foreach (string d in dirs)
            {
                try
                {
                    if (Directory.Exists(d) && File.Exists(Path.Combine(d, "ArduCopter.exe")))
                        return d;
                }
                catch { }
            }
            return null;
        }

        public override bool Loop()
        {
            // 页面/程序集晚加载时 1Hz 轻试到挂上为止，之后完全空转，不增加启动与切页负担
            if (!done) { try { Apply(); } catch { } }
            return true;
        }

        public override bool Exit() { return true; }
    }
}
