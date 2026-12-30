using Microsoft.Win32;
using System.Text.Json;

namespace DynamicIsland;

static partial class Settings
{
    internal static HolidayOptions Holiday { get; } = HolidayOptions.Load();

    internal sealed class HolidayOptions
    {
        public bool Enabled { get; set; }
        // Old profiles have no per-island choices. Preserve the global theme setting.
        public bool Main { get; set; } = true;
        public bool WeatherIsland { get; set; } = true;
        public bool Discord { get; set; } = true;
        public bool Clock { get; set; } = true;
        public bool Obs { get; set; } = true;
        public bool Tinsel { get; set; } = true;
        public bool Lights { get; set; } = true;
        public bool Snow { get; set; } = true;
        public bool Wind { get; set; }
        public bool Fireworks { get; set; } = true;
        public int Trim { get; set; }
        public int Glow { get; set; } = 1;
        public int Flake { get; set; } = 2;
        public int Weather { get; set; } = 1;
        public int Intensity { get; set; } = 45;
        public int Speed { get; set; } = 40;

        internal static HolidayOptions Load()
        {
            string json = Read("Holiday2027", "");
            if (json.Length == 0) return new();
            try
            {
                var value = JsonSerializer.Deserialize<HolidayOptions>(json) ?? new();
                value.Trim = Math.Clamp(value.Trim, 0, 2);
                value.Glow = Math.Clamp(value.Glow, 0, 2);
                value.Flake = Math.Clamp(value.Flake, 0, 2);
                value.Weather = Math.Clamp(value.Weather, 0, 4);
                value.Intensity = Math.Clamp(value.Intensity, 0, 100);
                value.Speed = Math.Clamp(value.Speed, 0, 100);
                return value;
            }
            catch (JsonException) { return new(); }
        }

        internal void Save() => Write("Holiday2027", JsonSerializer.Serialize(this), RegistryValueKind.String);
    }
}
