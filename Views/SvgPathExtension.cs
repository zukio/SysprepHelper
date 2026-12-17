using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;

namespace SysprepHelper.Views;

// WPF can render the path data from the bundled single-path SVG icons directly.
[MarkupExtensionReturnType(typeof(Geometry))]
public sealed class SvgPathExtension(string source) : MarkupExtension
{
    public bool PreserveViewBox { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var assembly = typeof(SvgPathExtension).Assembly.GetName().Name;
        var uri = new Uri($"/{assembly};component/{source}", UriKind.Relative);
        var resource = Application.GetResourceStream(uri)
            ?? throw new InvalidOperationException($"Missing SVG resource: {source}");
        using var stream = resource.Stream;
        XNamespace svg = "http://www.w3.org/2000/svg";
        var root = XDocument.Load(stream).Root;
        var data = (string?)root?.Element(svg + "path")?.Attribute("d")
            ?? throw new InvalidOperationException($"Missing SVG path: {source}");
        var geometry = Geometry.Parse(data);
        if (PreserveViewBox)
        {
            var viewBox = (string?)root?.Attribute("viewBox")
                ?? throw new InvalidOperationException($"Missing SVG viewBox: {source}");
            var viewport = Rect.Parse(viewBox);
            // A line has no fill, but gives Path.Stretch the bounds of the SVG canvas.
            geometry = new GeometryGroup
            {
                Children =
                {
                    new LineGeometry(viewport.TopLeft, viewport.BottomRight),
                    geometry
                }
            };
        }

        geometry.Freeze();
        return geometry;
    }
}
