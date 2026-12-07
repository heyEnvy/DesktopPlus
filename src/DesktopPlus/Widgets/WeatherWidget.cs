using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DesktopPlus.Config;

namespace DesktopPlus.Widgets;

internal sealed class WeatherWidget : TickingWidget
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly TextBlock _temperature = WidgetParts.Text(44, weight: FontWeights.Light);
    private readonly TextBlock _sky = WidgetParts.Text(15);
    private readonly TextBlock _place = WidgetParts.Text(13, subtle: true);
    private string? _city;
    private (double Lat, double Lon, string Name)? _where;
    private bool _busy;

    public WeatherWidget() : base(TimeSpan.FromMinutes(30))
    {
        Content = new StackPanel { Width = 220, Children = { _temperature, _sky, _place } };
        _temperature.Text = "--°";
        _place.Text = "Loading weather";
    }

    public void Refresh() => Tick();

    protected override async void Tick()
    {
        string city = Settings.Instance.WeatherCity.Trim();
        if (city.Length == 0)
        {
            _temperature.Text = "--°";
            _sky.Text = "No city set";
            _place.Text = "Settings → Widgets → Weather city";
            return;
        }

        if (_busy)
        {
            return;
        }

        _busy = true;
        try
        {
            if (_city != city || _where == null)
            {
                _where = await Locate(city);
                _city = city;
            }

            if (_where is not { } where)
            {
                _sky.Text = "City not found";
                _place.Text = city;
                return;
            }

            bool metric = Settings.Instance.WeatherUnit switch
            {
                TemperatureUnit.Celsius => true,
                TemperatureUnit.Fahrenheit => false,
                _ => RegionInfo.CurrentRegion.IsMetric,
            };
            string url = FormattableString.Invariant(
                $"https://api.open-meteo.com/v1/forecast?latitude={where.Lat}&longitude={where.Lon}&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto{(metric ? "" : "&temperature_unit=fahrenheit")}");
            using JsonDocument doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            JsonElement current = doc.RootElement.GetProperty("current");
            JsonElement daily = doc.RootElement.GetProperty("daily");
            _temperature.Text = $"{Math.Round(current.GetProperty("temperature_2m").GetDouble())}°";
            double high = daily.GetProperty("temperature_2m_max")[0].GetDouble(), low = daily.GetProperty("temperature_2m_min")[0].GetDouble();
            _sky.Text = Describe(current.GetProperty("weather_code").GetInt32());
            _place.Text = $"{where.Name}   H {Math.Round(high)}°  L {Math.Round(low)}°";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Info($"Weather unavailable: {ex.Message}");
            _place.Text = "Offline. Trying again in 30 minutes.";
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task<(double, double, string)?> Locate(string city)
    {
        string url = $"https://geocoding-api.open-meteo.com/v1/search?count=1&name={Uri.EscapeDataString(city)}";
        using JsonDocument doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        if (!doc.RootElement.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
        {
            return null;
        }

        JsonElement hit = results[0];
        return (hit.GetProperty("latitude").GetDouble(), hit.GetProperty("longitude").GetDouble(), hit.GetProperty("name").GetString() ?? city);
    }

    public static string Describe(int code) => code switch
    {
        0 => "Clear",
        1 => "Mostly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 or 56 or 57 => "Drizzle",
        61 or 63 or 66 => "Rain",
        65 or 67 => "Heavy rain",
        71 or 73 or 77 => "Snow",
        75 => "Heavy snow",
        80 or 81 => "Showers",
        82 => "Heavy showers",
        85 or 86 => "Snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm with hail",
        _ => "Unknown",
    };
}
