// ---------------------------------------------------------------------------
// NetGuard - Settings.cs  (Stage 14)
// Persisted user preferences in %APPDATA%\NetGuard\settings.xml.
// Hand-rolled minimal XML so it works on every .NET 4.x with zero deps.
// The Python mirror-test verifies the default file round-trips.
// ---------------------------------------------------------------------------

using System;
using System.Globalization;
using System.IO;
using System.Xml;

namespace NetGuard.Core
{
    public sealed class Settings
    {
        public Lang Language = Lang.En;          // actual UI language (resolved)
        public bool LanguageExplicit = false;    // did the user pick it explicitly?
        public ThemeKind Theme = ThemeKind.System;
        public GraphicsPref Graphics = GraphicsPref.Auto;
        public double WindowWidth = 980;
        public double WindowHeight = 680;
        public bool WindowMaximized = false;

        private static string FilePath()
        {
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(baseDir, "NetGuard", "settings.xml");
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                string path = FilePath();
                if (!File.Exists(path)) return s;
                XmlDocument doc = new XmlDocument();
                doc.Load(path);
                XmlNode root = doc.SelectSingleNode("netGuard");
                if (root == null) return s;

                s.LanguageExplicit = GetBool(root, "languageExplicit", false);
                string lang = GetStr(root, "language", "");
                if (lang == "fa") s.Language = Lang.Fa;
                else if (lang == "en") s.Language = Lang.En;
                else s.Language = Loc.DetectDefault();

                string theme = GetStr(root, "theme", "system");
                if (theme == "dark") s.Theme = ThemeKind.Dark;
                else if (theme == "light") s.Theme = ThemeKind.Light;
                else s.Theme = ThemeKind.System;

                string gfx = GetStr(root, "graphics", "auto");
                if (gfx == "low") s.Graphics = GraphicsPref.Low;
                else if (gfx == "high") s.Graphics = GraphicsPref.High;
                else s.Graphics = GraphicsPref.Auto;

                double w = GetDouble(root, "windowWidth", 980);
                double h = GetDouble(root, "windowHeight", 680);
                s.WindowWidth = Math.Max(720, Math.Min(1920, w));
                s.WindowHeight = Math.Max(540, Math.Min(1200, h));
                s.WindowMaximized = GetBool(root, "windowMaximized", false);
            }
            catch (Exception ex)
            {
                Log.Warn("Settings load failed, defaults used: " + ex.Message);
            }
            return s;
        }

        public void Save()
        {
            try
            {
                string path = FilePath();
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                XmlWriterSettings xws = new XmlWriterSettings();
                xws.Indent = true;
                xws.OmitXmlDeclaration = true;
                using (XmlWriter w = XmlWriter.Create(path, xws))
                {
                    w.WriteStartElement("netGuard");
                    w.WriteElementString("language", Language == Lang.Fa ? "fa" : "en");
                    w.WriteElementString("languageExplicit", LanguageExplicit ? "true" : "false");
                    w.WriteElementString("theme", Theme == ThemeKind.Dark ? "dark" : (Theme == ThemeKind.Light ? "light" : "system"));
                    w.WriteElementString("graphics", Graphics == GraphicsPref.Low ? "low" : (Graphics == GraphicsPref.High ? "high" : "auto"));
                    w.WriteElementString("windowWidth", WindowWidth.ToString("0", CultureInfo.InvariantCulture));
                    w.WriteElementString("windowHeight", WindowHeight.ToString("0", CultureInfo.InvariantCulture));
                    w.WriteElementString("windowMaximized", WindowMaximized ? "true" : "false");
                    w.WriteEndElement();
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Settings save failed: " + ex.Message);
            }
        }

        private static string GetStr(XmlNode root, string name, string fallback)
        {
            XmlNode n = root.SelectSingleNode(name);
            return (n != null && !string.IsNullOrEmpty(n.InnerText)) ? n.InnerText.Trim() : fallback;
        }

        private static bool GetBool(XmlNode root, string name, bool fallback)
        {
            string v = GetStr(root, name, "");
            if (v == "true" || v == "1") return true;
            if (v == "false" || v == "0") return false;
            return fallback;
        }

        private static double GetDouble(XmlNode root, string name, double fallback)
        {
            string v = GetStr(root, name, "");
            double d;
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return fallback;
        }
    }
}
