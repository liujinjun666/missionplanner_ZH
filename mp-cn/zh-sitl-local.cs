using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace ZhSitlLocal
{
    // SITL 仿真离线本地化：官方 exe 一字不动。
    // MP 自己的 sitldirectory（Settings.GetUserDataDirectory()+"sitl"，本机是「文档\Mission Planner\sitl」）
    // 里已经有 SITL 文件时，把版本下拉切到「Skip Download」—— CheckandGetSITLImage 走 release_type=null
    // 的原生离线分支，直接返回 sitldirectory 里的 exe，不下载、不混目录。
    // 只有 sitldirectory 缺文件时才退回 BundledPath（指向预置目录）方案。
    // 注意：Plugin.Loop() 在后台线程，所有控件操作必须排队回 UI 线程。
    public class ZhSitlLocalPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhSitlLocal"; } }
        public override string Version { get { return "1.1"; } }
        public override string Author { get { return "local"; } }

        volatile bool done;
        volatile bool pending;

        public override bool Init() { return true; }

        public override bool Loaded()
        {
            loopratehz = 1;
            Queue();
            return true;
        }

        void Queue()
        {
            if (done || pending) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed || !mf.IsHandleCreated) return;
                pending = true;
                mf.BeginInvoke((Action)Apply);
            }
            catch { pending = false; }
        }

        // 只在 UI 线程执行
        void Apply()
        {
            pending = false;
            if (done) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;
                Control page = FindSitl(mf);
                if (page == null) return;   // 仿真页还没创建，下个 tick 再试

                string sitldir = null;
                FieldInfo df = page.GetType().GetField("sitldirectory",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (df != null) sitldir = df.GetValue(page) as string;

                bool localReady = !string.IsNullOrEmpty(sitldir) &&
                                  File.Exists(Path.Combine(sitldir, "ArduCopter.exe"));

                if (!localReady)
                {
                    // 主目录里没有 SITL 文件：退回 BundledPath，指向其它预置了 ArduCopter.exe 的目录
                    string alt = FindAltDir(sitldir);
                    if (alt != null) SetBundled(alt);
                    done = true;          // 都没有就保持官方在线下载逻辑，不再重试
                    return;
                }

                ComboBox cb = FindCombo(page, "cmb_version");
                if (cb == null) return;   // 控件还没就绪，下个 tick 再试
                int skip = FindSkipIndex(cb);
                if (cb.SelectedIndex != skip)
                {
                    try { cb.SelectedIndex = skip; } catch { }
                }
                done = true;
            }
            catch { }
        }

        // 版本下拉字典顺序：Latest (Dev)=0 / Beta=1 / Stable=2 / Skip Download=3
        int FindSkipIndex(ComboBox cb)
        {
            for (int i = 0; i < cb.Items.Count; i++)
            {
                object it = cb.Items[i];
                string key = null;
                if (it is DictionaryEntry)
                    key = Convert.ToString(((DictionaryEntry)it).Key);
                else if (it != null)
                {
                    PropertyInfo pi = it.GetType().GetProperty("Key");
                    key = pi != null ? Convert.ToString(pi.GetValue(it, null)) : it.ToString();
                }
                if (key == "Skip Download") return i;
            }
            return 3;
        }

        bool SetBundled(string dir)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = a.GetType("MissionPlanner.GCSViews.SITL", false); }
                catch { }
                if (t != null) break;
            }
            if (t == null) return false;
            FieldInfo fi = t.GetField("BundledPath", BindingFlags.Public | BindingFlags.Static);
            if (fi == null) return false;
            fi.SetValue(null, dir);
            return true;
        }

        // 备用目录：与 sitldirectory 对齐的常见位置（必须真有 SITL 可执行文件才返回）
        string FindAltDir(string skipDir)
        {
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string[] dirs = new string[]
            {
                Path.Combine(docs, "Mission Planner", "sitl"),
                Path.Combine(common, "Mission Planner", "sitl"),
                Path.Combine(appdata, "Mission Planner", "sitl")
            };
            foreach (string d in dirs)
            {
                try
                {
                    if (skipDir != null &&
                        string.Equals(Path.GetFullPath(d).TrimEnd('\\'), Path.GetFullPath(skipDir).TrimEnd('\\'),
                                      StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (Directory.Exists(d) && File.Exists(Path.Combine(d, "ArduCopter.exe")))
                        return d;
                }
                catch { }
            }
            return null;
        }

        ComboBox FindCombo(Control root, string name)
        {
            foreach (Control c in All(root))
                if (c.Name == name && c is ComboBox) return (ComboBox)c;
            return null;
        }

        Control FindSitl(Control root)
        {
            foreach (Control c in All(root))
                if (c.GetType().Name == "SITL" && c.Name == "SITL") return c;
            return null;
        }

        System.Collections.Generic.IEnumerable<Control> All(Control root)
        {
            if (root == null) yield break;
            yield return root;
            foreach (Control c in root.Controls)
                foreach (Control x in All(c)) yield return x;
        }

        public override bool Loop()
        {
            // 1Hz 只负责把动作排回 UI 线程，完成后空转，不增加启动与切页负担
            if (!done) Queue();
            return true;
        }

        public override bool Exit() { return true; }
    }
}
