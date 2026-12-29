using System.Text.Json.Nodes;
using Microsoft.Maui.Graphics;
using MapFont = Microsoft.Maui.Graphics.Font;

namespace QuettaRide.Mobile;

// Georeferenced landmark diagram for the development provider. It never depicts roads.
public sealed class PinMap : GraphicsView, IDrawable
{
    private static readonly (string English, string Urdu, double Lat, double Lng, bool LabelLeft, bool LabelAbove)[] Places =
    [
        ("Railway Station", "ریلوے اسٹیشن", 30.1943, 67.0000, true, false),
        ("Civil Hospital", "سول ہسپتال", 30.1985, 67.0098, false, true),
        ("Liaquat Bazaar", "لیاقت بازار", 30.1949, 67.0125, false, false),
        ("Meezan Chowk", "میزان چوک", 30.1927, 67.0135, true, false),
        ("University", "جامعہ بلوچستان", 30.1662, 66.9901, false, true)
    ];

    private readonly JsonNode? pickup, destination;
    private readonly List<(double Lat,double Lng,int Count)> zones;
    private readonly bool urdu;
    private readonly double midLat, midLng, latitudeSpan, eastSpan, longitudeFactor;
    private (double Lat, double Lng)? selection;
    private PointF? tap;
    public Action<double, double>? Picked { get; set; }

    public PinMap(JsonNode? from, JsonNode? to, JsonArray? availability = null)
    {
        pickup = from;
        destination = to;
        zones=availability?.OfType<JsonNode>().Select(z=>(z.Num("lat"),z.Num("lng"),(int)z.Num("count"))).ToList()??[];
        urdu = Preferences.Get("urdu", false);
        FlowDirection = FlowDirection.LeftToRight;
        var points = Places.Select(p => (p.Lat, p.Lng)).ToList();
        points.AddRange(zones.Select(z=>(z.Lat,z.Lng)));
        foreach (var stop in new[] { pickup, destination })
            if (stop != null) points.Add((stop.Num("lat"), stop.Num("lng")));

        var minLat = points.Min(p => p.Lat);
        var maxLat = points.Max(p => p.Lat);
        var minLng = points.Min(p => p.Lng);
        var maxLng = points.Max(p => p.Lng);
        midLat = (maxLat + minLat) / 2;
        midLng = (maxLng + minLng) / 2;
        longitudeFactor = Math.Max(.01, Math.Cos(midLat * Math.PI / 180));
        latitudeSpan = Math.Max(.008, maxLat - minLat);
        eastSpan = Math.Max(.008, (maxLng - minLng) * longitudeFactor);

        Drawable = this;
        StartInteraction += (_, e) => tap = e.Touches.Length == 1 ? e.Touches[0] : null;
        DragInteraction += (_, e) =>
        {
            if (tap is { } start && (e.Touches.Length != 1 || !IsTap(start, e.Touches[0]))) tap = null;
        };
        CancelInteraction += (_, _) => tap = null;
        EndInteraction += (_, e) =>
        {
            var start = tap;
            tap = null;
            if (Picked == null || start == null || e.Touches.Length > 1) return;
            var point = e.Touches.Length == 0 ? start.Value : e.Touches[0];
            if (!IsTap(start.Value, point) || point.X < 0 || point.X > Width || point.Y < 0 || point.Y > Height) return;
            var scale = ProjectionScale(Width, Height);
            var lat = Math.Clamp(midLat - (point.Y - Height / 2) / scale, -90, 90);
            var lng = Math.Clamp(midLng + (point.X - Width / 2) / (scale * longitudeFactor), -180, 180);
            selection = (lat, lng);
            Picked(lat, lng);
            Invalidate();
        };
        Loaded += (_, _) => { if (Application.Current is { } app) app.RequestedThemeChanged += ThemeChanged; };
        Unloaded += (_, _) => { if (Application.Current is { } app) app.RequestedThemeChanged -= ThemeChanged; };
    }

    private void ThemeChanged(object? sender, AppThemeChangedEventArgs e) => Invalidate();
    private static bool IsTap(PointF a, PointF b) => Math.Abs(a.X - b.X) < 10 && Math.Abs(a.Y - b.Y) < 10;
    private double ProjectionScale(double width, double height) =>
        Math.Min(Math.Max(1, width - 60) / eastSpan, Math.Max(1, height - 76) / latitudeSpan);

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var width = (float)Width;
        var height = (float)Height;
        if (width < 48 || height < 48) return;
        bool dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        Color Tone(string light, string night) => Color.FromArgb(dark ? night : light);
        var paper = Tone("#e9edf4", "#1d2633");
        var grid = Tone("#ced4dd", "#303a4a");
        var ink = Tone("#232d3c", "#e0e6ee");
        var marker = Tone("#0F6B50", "#8FCBB4");
        var amber = Tone("#F5B644", "#FFCC70");
        var scale = ProjectionScale(width, height);
        float X(double lng) => (float)(width / 2 + (lng - midLng) * longitudeFactor * scale);
        float Y(double lat) => (float)(height / 2 - (lat - midLat) * scale);
        canvas.FillColor = paper;
        canvas.FillRoundedRectangle(0, 0, width, height, 16);
        // Graticule intervals are powers of ten in geographic degrees.
        double step = Math.Pow(10, Math.Ceiling(Math.Log10(27 / scale)));
        var latLimit = height / (2 * scale);
        var lonLimit = width / (2 * scale * longitudeFactor);
        canvas.StrokeColor = grid;
        canvas.StrokeSize = 1;
        for (double lng = Math.Ceiling((midLng - lonLimit) / step) * step; lng < midLng + lonLimit; lng += step)
            if (X(lng) > 8 && X(lng) < width - 8) canvas.DrawLine(X(lng), 4, X(lng), height - 4);
        for (double lat = Math.Ceiling((midLat - latLimit) / step) * step; lat < midLat + latLimit; lat += step)
            if (Y(lat) > 8 && Y(lat) < height - 8) canvas.DrawLine(4, Y(lat), width - 4, Y(lat));

        canvas.Font = MapFont.DefaultBold;
        canvas.FontSize = 11;
        canvas.FontColor = ink;
        canvas.DrawString(urdu ? "کوئٹہ" : "Quetta", 12, 20, HorizontalAlignment.Left);

        var pins = Places.Select(p => new RectF(X(p.Lng) - 4, Y(p.Lat) - 4, 8, 8)).ToList();
        var occupied = new List<RectF>(pins) { new RectF(8, 4, 55, 22) };
        foreach (var stop in new[] { pickup, destination })
            if (stop != null) occupied.Add(new RectF(X(stop.Num("lng")) - 9, Y(stop.Num("lat")) - 9, 18, 18));

        canvas.Font = MapFont.Default;
        canvas.FontSize = 12;
        foreach (var place in Places)
        {
            var x = X(place.Lng);
            var y = Y(place.Lat);
            var name = urdu ? place.Urdu : place.English;
            var boxWidth = canvas.GetStringSize(name, MapFont.Default, 12).Width + 8;
            float boxHeight = urdu ? 21 : 18;
            var label = LabelPosition(x, y, boxWidth, boxHeight, place.LabelLeft, place.LabelAbove);
            if (label is { } box)
            {
                occupied.Add(box);
                canvas.StrokeColor = ink;
                canvas.StrokeSize = 1;
                canvas.DrawLine(x, y, Math.Clamp(x, box.Left, box.Right), Math.Clamp(y, box.Top, box.Bottom));
                canvas.FillColor = paper;
                canvas.FillRoundedRectangle(box.X, box.Y, box.Width, box.Height, 5);
                canvas.FontColor = ink;
                canvas.DrawString(name, box.X, box.Y, box.Width, box.Height, HorizontalAlignment.Center,
                    VerticalAlignment.Center, TextFlow.OverflowBounds, 0);
            }
            canvas.FillColor = ink;
            canvas.FillCircle(x, y, 3);
        }

        foreach(var zone in zones)
        {
            var x=X(zone.Lng);var y=Y(zone.Lat);
            canvas.FillColor=marker;canvas.FillCircle(x,y,12);
            canvas.FontColor=paper;canvas.Font=MapFont.DefaultBold;canvas.FontSize=11;
            canvas.DrawString(zone.Count.ToString(),x-12,y-12,24,24,HorizontalAlignment.Center,VerticalAlignment.Center);
        }
        // Shape, as well as color, distinguishes the pickup from the destination.
        if (pickup != null)
        {
            var x = X(pickup.Num("lng")); var y = Y(pickup.Num("lat"));
            canvas.FillColor = paper; canvas.FillCircle(x, y, 9);
            canvas.FillColor = marker; canvas.FillCircle(x, y, 7);
            canvas.FillColor = paper; canvas.FillCircle(x, y, 2.5f);
        }
        if (destination != null)
        {
            var x = X(destination.Num("lng")); var y = Y(destination.Num("lat"));
            canvas.FillColor = ink; canvas.FillRoundedRectangle(x - 7, y - 7, 14, 14, 3);
            canvas.FillColor = amber; canvas.FillRoundedRectangle(x - 5, y - 5, 10, 10, 2);
        }
        if (selection is { } chosen)
        {
            var x = X(chosen.Lng); var y = Y(chosen.Lat);
            canvas.StrokeSize = 4;
            canvas.StrokeColor = paper;
            canvas.DrawCircle(x, y, 11);
            canvas.StrokeSize = 2;
            canvas.StrokeColor = ink;
            canvas.DrawCircle(x, y, 11);
            canvas.FillColor = ink;
            canvas.FillCircle(x, y, 2);
        }

        RectF? LabelPosition(float x, float y, float w, float h, bool left, bool above)
        {
            if (w > width - 8) return null;
            foreach (var gap in new[] { 0, 12, 26 })
            foreach (var (before, over) in new[] { (left, above), (!left, above), (left, !above), (!left, !above) })
            {
                var box = new RectF(Math.Clamp(before ? x - w - 6 : x + 6, 4, width - w - 4),
                    over ? y - h - gap : y + gap, w, h);
                if (box.Top >= 2 && box.Bottom <= height - 2 && !occupied.Any(used => used.IntersectsWith(box)))
                    return box;
            }
            return null;
        }
    }
}
