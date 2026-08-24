// ---------------------------------------------------------------------------
// NetGuard - Icons.cs
// All icons are vector Path geometries drawn in code (no external assets),
// so a single exe carries its whole UI. Stroke icons scale via Stretch=Uniform.
// ---------------------------------------------------------------------------

using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NetGuard.Ui
{
    public static class Icons
    {
        private sealed class IconDef
        {
            public string Data; public bool Filled; public double Thickness;
            public IconDef(string data, bool filled, double thickness)
            { Data = data; Filled = filled; Thickness = thickness; }
        }

        private static readonly Dictionary<string, IconDef> Defs = new Dictionary<string, IconDef>();

        static Icons()
        {
            Defs["shield"]   = new IconDef("M12 2 L20 5.5 V11 C20 16.6 16.7 20.6 12 22 C7.3 20.6 4 16.6 4 11 V5.5 Z", true, 0);
            Defs["search"]   = new IconDef("M15.8 15.8 L21 21 M10 17.2 A7.2 7.2 0 1 0 10 2.8 A7.2 7.2 0 0 0 10 17.2 Z", false, 2);
            Defs["refresh"]  = new IconDef("M20.5 12 A8.5 8.5 0 1 1 17.7 5.6 M18.5 1.5 L18.5 6.8 L13.2 6.8", false, 2);
            Defs["add"]      = new IconDef("M12 5 V19 M5 12 H19", false, 2.2);
            Defs["globe"]    = new IconDef("M12 3 A9 9 0 1 0 12.01 3 M3 12 H21 M12 3 C8.2 7.6 8.2 16.4 12 21 C15.8 16.4 15.8 7.6 12 3 Z", false, 1.6);
            Defs["sun"]      = new IconDef("M12 7.5 A4.5 4.5 0 1 0 12.01 7.5 M12 1.5 V3.5 M12 20.5 V22.5 M1.5 12 H3.5 M20.5 12 H22.5 M4.6 4.6 L6 6 M18 18 L19.4 19.4 M19.4 4.6 L18 6 M6 18 L4.6 19.4", false, 2);
            Defs["moon"]     = new IconDef("M21 14.5 A9 9 0 1 1 9.5 3 A7.2 7.2 0 0 0 21 14.5 Z", false, 1.8);
            Defs["close"]    = new IconDef("M6 6 L18 18 M18 6 L6 18", false, 2);
            Defs["min"]      = new IconDef("M5 18.2 H19", false, 2.2);
            Defs["max"]      = new IconDef("M6.2 6.2 H17.8 V17.8 H6.2 Z", false, 2);
            Defs["restore"]  = new IconDef("M8.5 8.5 H17.8 V17.8 H8.5 Z M6.2 15.5 V6.2 H15.5", false, 2);
            Defs["warn"]     = new IconDef("M12 3.2 L22.3 20.8 H1.7 Z M12 9.5 V14.5 M12 17.2 V17.4", false, 1.8);
            Defs["gamepad"]  = new IconDef("M7 8 H17 A5 5 0 0 1 22 13 V14.5 A3.5 3.5 0 0 1 15.8 16.6 L15 17.2 H9 L8.2 16.6 A3.5 3.5 0 0 1 2 14.5 V13 A5 5 0 0 1 7 8 Z M7 10.8 V14.2 M5.3 12.5 H8.7 M15.7 11.4 V11.42 M18.3 13.2 V13.22", false, 1.6);
            Defs["play"]     = new IconDef("M8 5.5 L18.5 12 L8 18.5 Z", true, 0);
            Defs["power"]    = new IconDef("M12 3 V11 M6.6 6.2 A8 8 0 1 0 17.4 6.2", false, 2);
            Defs["admin"]    = new IconDef("M12 2.5 L20 6 V11.5 C20 16.8 16.6 20.5 12 21.8 C7.4 20.5 4 16.8 4 11.5 V6 Z M8.6 12 L11 14.5 L15.6 9.6", false, 1.8);
            Defs["trash"]    = new IconDef("M4.5 6.8 H19.5 M9 6.8 V4.5 H15 V6.8 M6.5 6.8 L7.4 20.5 H16.6 L17.5 6.8 M10 10.5 V17 M14 10.5 V17", false, 1.7);
            Defs["windows"]  = new IconDef("M3.5 5.8 L10.4 4.9 V11.2 H3.5 Z M12.1 4.6 L20.9 3.4 V11.2 H12.1 Z M3.5 12.8 H10.4 V19.1 L3.5 18.2 Z M12.1 12.8 H20.9 V20.6 L12.1 19.4 Z", true, 0);
            Defs["app"]      = new IconDef("M4 4.8 A1.8 1.8 0 0 1 5.8 3 H18.2 A1.8 1.8 0 0 1 20 4.8 V19.2 A1.8 1.8 0 0 1 18.2 21 H5.8 A1.8 1.8 0 0 1 4 19.2 Z M8 7.8 H16 M8 11.5 H16 M8 15.2 H13", false, 1.7);
            Defs["lang"]     = new IconDef("M12.5 3.5 C7.5 8 6.5 15.5 12 21 M4 8.5 H16 M6 5.5 H14.5 M12.5 3.5 A26 26 0 0 1 12 21 M3 21 C8 21 11 17.5 12.5 13.5", false, 1.7);
        }

        private static readonly Dictionary<string, Geometry> Cache = new Dictionary<string, Geometry>();

        /// <summary>Shared, frozen geometry for a named icon (used by factories).</summary>
        public static Geometry GeometryOf(string name)
        {
            IconDef def;
            if (!Defs.TryGetValue(name, out def)) def = Defs["app"];
            Geometry geo;
            if (!Cache.TryGetValue(name, out geo))
            {
                geo = Geometry.Parse(def.Data);
                geo.Freeze();
                Cache[name] = geo;
            }
            return geo;
        }

        /// <summary>Create a scalable vector icon. size = width/height in px.</summary>
        public static Path Make(string name, Brush brush, double size)
        {
            IconDef def;
            if (!Defs.TryGetValue(name, out def)) def = Defs["app"];

            Geometry geo = GeometryOf(name);

            Path p = new Path();
            p.Data = geo;
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            if (def.Filled)
            {
                p.Fill = brush;
            }
            else
            {
                p.Stroke = brush;
                p.StrokeThickness = def.Thickness;
                p.StrokeStartLineCap = PenLineCap.Round;
                p.StrokeEndLineCap = PenLineCap.Round;
                p.StrokeLineJoin = PenLineJoin.Round;
            }
            return p;
        }
    }
}
