using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Lunaris
{
    [DataContract]
    public sealed class BrightnessPresetDisplay
    {
        [DataMember] public string ScreenId;
        [DataMember] public string Label;
        [DataMember] public int? Percent;
    }

    [DataContract]
    public sealed class BrightnessPreset
    {
        [DataMember] public string Name;
        [DataMember] public List<BrightnessPresetDisplay> Displays = new List<BrightnessPresetDisplay>();

        internal static List<BrightnessPreset> NormalizeList(List<BrightnessPreset> presets)
        {
            var result = new List<BrightnessPreset>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in presets ?? new List<BrightnessPreset>()) {
                if (preset == null || String.IsNullOrWhiteSpace(preset.Name) || preset.Displays == null) continue;
                preset.Name = preset.Name.Trim();
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                preset.Displays = preset.Displays.FindAll(d => d != null && !String.IsNullOrWhiteSpace(d.ScreenId) &&
                    d.Percent.HasValue && d.Percent >= 0 && d.Percent <= 100 && ids.Add(d.ScreenId));
                if (preset.Displays.Count != 0 && names.Add(preset.Name)) result.Add(preset);
            }
            return result;
        }
    }
}
