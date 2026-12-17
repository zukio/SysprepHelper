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
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var assembly = typeof(SvgPathExtension).Assembly.GetName().Name;
        var uri = new Uri($"/{assembly};component/{source}", UriKind.Relative);
        var resource = Application.GetResourceStream(uri)
            ?? throw new InvalidOperationException($"Missing SVG resource: {source}");
        using var stream = resource.Stream;
        XNamespace svg = "http://www.w3.org/2000/svg";
        var path = XDocument.Load(stream).Root?.Element(svg + "path");
        var data = (string?)path?.Attribute("d")
            ?? throw new InvalidOperationException($"Missing SVG path: {source}");
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }
}
