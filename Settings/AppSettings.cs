using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;
using NothingHeadphoneA.Protocol;

namespace NothingHeadphoneA.Settings
{
    public class AppSettings
    {
        public string LastMac = "";
        public string LastName = "";
        public bool ShowTaskbarWidget = true;
        public int WidgetX = -1;
        public int WidgetY = -1;
        public byte LastAncLevel = (byte)AncMode.High;
        public float SimpleBass = 0f;
        public float SimpleMid = 0f;
        public float SimpleTreble = 0f;
        public EqBand[] Saved8Bands = NothingProtocol.CreateDefault8Bands();

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "NothingHeadphoneA");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                string path = SettingsPath;
                if (!File.Exists(path)) return s;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim();
                    string v = raw.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "LastMac": s.LastMac = v; break;
                        case "LastName": s.LastName = v; break;
                        case "ShowTaskbarWidget": s.ShowTaskbarWidget = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)); break;
                        case "WidgetX": int.TryParse(v, out s.WidgetX); break;
                        case "WidgetY": int.TryParse(v, out s.WidgetY); break;
                        case "LastAncLevel": byte.TryParse(v, out s.LastAncLevel); break;
                        case "SimpleBass": float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out s.SimpleBass); break;
                        case "SimpleMid": float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out s.SimpleMid); break;
                        case "SimpleTreble": float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out s.SimpleTreble); break;
                        default:
                            if (k.StartsWith("Band"))
                            {
                                int idx;
                                if (int.TryParse(k.Substring(4), out idx) && idx >= 0 && idx < s.Saved8Bands.Length)
                                {
                                    string[] parts = v.Split(',');
                                    if (parts.Length >= 3)
                                    {
                                        float g, f, q;
                                        if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out g))
                                            s.Saved8Bands[idx].Gain = g;
                                        if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                                            s.Saved8Bands[idx].Frequency = f;
                                        if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out q))
                                            s.Saved8Bands[idx].Q = q;
                                    }
                                }
                            }
                            break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("LastMac=" + LastMac);
                sb.AppendLine("LastName=" + LastName);
                sb.AppendLine("ShowTaskbarWidget=" + (ShowTaskbarWidget ? "1" : "0"));
                sb.AppendLine("WidgetX=" + WidgetX);
                sb.AppendLine("WidgetY=" + WidgetY);
                sb.AppendLine("LastAncLevel=" + LastAncLevel);
                sb.AppendLine("SimpleBass=" + SimpleBass.ToString("0.0", CultureInfo.InvariantCulture));
                sb.AppendLine("SimpleMid=" + SimpleMid.ToString("0.0", CultureInfo.InvariantCulture));
                sb.AppendLine("SimpleTreble=" + SimpleTreble.ToString("0.0", CultureInfo.InvariantCulture));
                for (int i = 0; i < Saved8Bands.Length; i++)
                {
                    EqBand b = Saved8Bands[i];
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "Band{0}={1:0.0},{2:0},{3:0.00}", i, b.Gain, b.Frequency, b.Q));
                }
                File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "NothingHeadphoneA";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && val.ToString().Length > 0;
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(RunValueName, "\"" + exePath + "\" --watch");
                    else
                        key.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }
    }
}
