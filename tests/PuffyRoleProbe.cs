using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland;

sealed partial class WindowProbe
{
    static void CheckPuffyScopedRoles(Action<bool,string> check)
    {
        (PuffyRole Role,Glyph Kind)[] roles =
        [
            (PuffyRole.DiscordCall,Glyph.Headphones), (PuffyRole.DiscordMoves,Glyph.Plus),
            (PuffyRole.DiscordMention,Glyph.Pointer), (PuffyRole.Serein,Glyph.Quote),
            (PuffyRole.Operations,Glyph.Folder), (PuffyRole.KaraokeProgress,Glyph.Lines),
            (PuffyRole.IconSets,Glyph.IconSets), (PuffyRole.KaraokeBar,Glyph.Lines),
            (PuffyRole.ColorRim,Glyph.Rim), (PuffyRole.MiniProgress,Glyph.Lines),
            (PuffyRole.TextEffects,Glyph.Sparkle), (PuffyRole.OutlineColor,Glyph.Rim),
        ];
        static byte[] Draw(IslandIconPack pack, Glyph kind, PuffyRole role, int size, Brush? fill = null)
        {
            var owner = new Grid();
            IconPackTheme.SetPack(owner,pack);
            var icon = new Icon { Kind=kind,Width=size,Height=size,Fill=fill??Brushes.White };
            PuffyGlyphRole.SetKind(icon,role);
            owner.Children.Add(icon);
            owner.Measure(new Size(size,size));
            owner.Arrange(new Rect(0,0,size,size));
            owner.UpdateLayout();
            return PackPixels(icon);
        }
        foreach (var (role,kind) in roles)
        {
            foreach (int size in new[]{17,22})
            {
                var old = Draw(IslandIconPack.Puffy,kind,PuffyRole.None,size);
                var revised = Draw(IslandIconPack.Puffy,kind,role,size);
                check(revised.Any(px=>px>100) && !revised.SequenceEqual(old), $"scoped Puffy {role} is distinct and readable at {size}px");
                foreach (var pack in new[]{IslandIconPack.Dynamic,IslandIconPack.Animated})
                    check(Draw(pack,kind,PuffyRole.None,size).SequenceEqual(Draw(pack,kind,role,size)),
                        $"scoped Puffy {role} preserves {pack} at {size}px");
            }
        }
        var originalLine = Draw(IslandIconPack.Puffy,Glyph.Lines,PuffyRole.None,17);
        check(!originalLine.SequenceEqual(Draw(IslandIconPack.Puffy,Glyph.Lines,PuffyRole.KaraokeBar,17)) &&
            !originalLine.SequenceEqual(Draw(IslandIconPack.Puffy,Glyph.Lines,PuffyRole.MiniProgress,17)),
            "shared Lines keeps the default for unscoped Change Line and other rows");
        var tint = Draw(IslandIconPack.Puffy,Glyph.Headphones,PuffyRole.DiscordCall,22,Brushes.Red);
        check(Enumerable.Range(0,tint.Length/4).Any(i=>tint[i*4+2]>100)
            && Enumerable.Range(0,tint.Length/4).All(i=>tint[i*4]==0&&tint[i*4+1]==0),
            "scoped original Puffy call asset uses caller ink");
        Geometry join=PuffyGlyphRole.NoticeMark(PuffyRole.DiscordJoined)!;
        Geometry leave=PuffyGlyphRole.NoticeMark(PuffyRole.DiscordLeft)!;
        check(join.IsFrozen&&leave.IsFrozen&&!join.IsEmpty()&&!leave.IsEmpty()
            && join.FillContains(new Point(14.5,14.8)) && !leave.FillContains(new Point(14.5,11.8))
            && leave.FillContains(new Point(21.6,14.8)) && !join.FillContains(new Point(21.6,11.8)),
            "join and leave provide separate frozen filled badge silhouettes");
    }
}
