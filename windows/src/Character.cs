using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace DotDesk
{
    // A small reader for our own embedded SVG. No external paths, scripts or URI resolution.
    internal sealed class Character : Viewbox
    {
        readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        readonly Dictionary<string, Canvas> layers = new Dictionary<string, Canvas>();
        readonly ScaleTransform blink = new ScaleTransform(1, 1, 73, 58);
        readonly RotateTransform tilt = new RotateTransform(0, 90, 150);
        readonly TranslateTransform look = new TranslateTransform();

        internal UIElement Lids { get { return layers["eyes"]; } }
        internal Canvas Glasses { get { return layers["glasses"]; } }
        internal Point EyeCenter { get { return new Point(54,58); } }
        internal Character()
        {
            using (Stream stream = typeof(Character).Assembly.GetManifestResourceStream("xiaopi.svg"))
            {
                var root = XDocument.Load(stream).Root;
                var art = new Canvas { Width = Number(root, "width"), Height = Number(root, "height") };
                LoadGroup(root, art);
                Child = art;
            }
            var face = new TransformGroup();
            face.Children.Add(blink);
            layers["glasses"].RenderTransform = look;
            layers["eyes"].RenderTransform = face;
            layers["body"].RenderTransform = tilt;
        }

        static double Number(XElement el, string name, double fallback = 0)
        {
            var a = el.Attribute(name);
            return a == null ? fallback : double.Parse(a.Value, CultureInfo.InvariantCulture);
        }

        static Color Rgb(string value)
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }

        void Gradient(XElement el)
        {
            GradientBrush brush;
            if (el.Name.LocalName == "radialGradient")
            {
                var center = new Point(Number(el,"cx"), Number(el,"cy"));
                brush = new RadialGradientBrush { Center = center, GradientOrigin = center,
                    RadiusX = Number(el,"r"), RadiusY = Number(el,"r") };
            }
            else
            {
                brush = new LinearGradientBrush {
                    StartPoint = new Point(Number(el,"x1"), Number(el,"y1")),
                    EndPoint = new Point(Number(el,"x2"), Number(el,"y2")) };
            }
            foreach (var stop in el.Elements())
            {
                var color = Rgb((string)stop.Attribute("stop-color"));
                color.A = (byte)(255 * Number(stop,"stop-opacity",1));
                brush.GradientStops.Add(new GradientStop(color, Number(stop,"offset")));
            }
            brush.Freeze();
            brushes.Add((string)el.Attribute("id"), brush);
        }

        Brush Paint(string value)
        {
            if (value == null || value == "none") return null;
            if (value.StartsWith("url(#", StringComparison.Ordinal))
                return brushes[value.Substring(5, value.Length - 6)];
            return new SolidColorBrush(Rgb(value));
        }

        void LoadGroup(XElement el, Canvas group)
        {
            foreach (var part in el.Elements())
            {
                Geometry geometry;
                switch (part.Name.LocalName)
                {
                    case "title": continue;
                    case "defs":
                        foreach (var grad in part.Elements()) Gradient(grad);
                        continue;
                    case "g":
                        var layer = new Canvas { Width = group.Width, Height = group.Height };
                        layers.Add((string)part.Attribute("id"), layer);
                        LoadGroup(part, layer);
                        group.Children.Add(layer);
                        continue;
                    case "path":
                        geometry = Geometry.Parse((string)part.Attribute("d"));
                        break;
                    case "ellipse":
                        geometry = new EllipseGeometry(new Point(Number(part,"cx"), Number(part,"cy")),
                            Number(part,"rx"), Number(part,"ry"));
                        break;
                    default: throw new InvalidDataException("Unsupported character layer");
                }
                geometry.Freeze();
                group.Children.Add(new System.Windows.Shapes.Path {
                    Data = geometry, Fill = Paint((string)part.Attribute("fill")),
                    Stroke = Paint((string)part.Attribute("stroke")), StrokeThickness = Number(part,"stroke-width",1),
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round, Opacity = Number(part,"opacity",1)
                });
            }
        }

        internal void Blink()
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            blink.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, .12,
                TimeSpan.FromMilliseconds(85)) { AutoReverse = true, FillBehavior = FillBehavior.Stop });
        }

        internal void Greet()
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            tilt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, -3,
                TimeSpan.FromMilliseconds(230)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(2),
                    EasingFunction = new SineEase(), FillBehavior = FillBehavior.Stop });
        }

        internal void Look(double x, double y)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            look.X = x * 3;
            look.Y = y * 2.5;
        }

        internal static BitmapSource Render(int size)
        {
            var character = new Character();
            var box = new Size(size, size);
            character.Measure(box);
            character.Arrange(new Rect(box));
            character.UpdateLayout();
            var result = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            result.Render(character);
            return result;
        }
    }
}
