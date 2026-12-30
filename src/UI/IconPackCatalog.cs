using System.Windows;

namespace DynamicIsland;

public enum IslandIconPack { Dynamic = 0, Animated = 1, Puffy = 2 }

// Inherited by the visual tree, including lazily loaded pages. A pack sample can
// override it locally without changing the actual selection.
public static class IconPackTheme
{
    public static readonly DependencyProperty PackProperty = DependencyProperty.RegisterAttached(
        "Pack", typeof(IslandIconPack), typeof(IconPackTheme),
        new FrameworkPropertyMetadata(IslandIconPack.Dynamic, FrameworkPropertyMetadataOptions.Inherits,
            (o, _) => { if (o is Icon icon) icon.OnPackChanged(); }));

    public static IslandIconPack GetPack(DependencyObject o) => (IslandIconPack)o.GetValue(PackProperty);
    public static void SetPack(DependencyObject o, IslandIconPack pack) => o.SetValue(PackProperty, pack);
}
