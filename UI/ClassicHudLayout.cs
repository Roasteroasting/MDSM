using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
namespace MDSM.UI;
internal static class ClassicHudLayout
{
    internal static int Scale(Viewport v)=>Math.Max(1,Math.Min(v.Width/320,v.Height/240));
    internal static Rectangle Bar(Viewport v){int s=Scale(v);return new(v.X+(v.Width-182*s)/2,v.Y+v.Height-22*s,182*s,22*s);}
    internal static Rectangle Slot(Viewport v,int slot){var b=Bar(v);int s=Scale(v);return new(b.X+(1+slot*20)*s,b.Y+s,20*s,20*s);}
    internal static Rectangle Selection(Viewport v,int slot){var b=Bar(v);int s=Scale(v);return new(b.X+(slot*20-1)*s,b.Y-s,24*s,24*s);}
    internal static Rectangle Armor(Viewport v){var b=Bar(v);int s=Scale(v);return new(b.Right-82*s,b.Y-10*s,81*s,9*s);}
    internal static Rectangle BootsIndicator(Viewport v)
    {
        Rectangle bar=Bar(v);
        int scale=Scale(v);
        return new(bar.Center.X-4*scale,bar.Y-10*scale,8*scale,8*scale);
    }
    internal static Rectangle SelectedItemLabel(Viewport v, int characters, bool creative, int armorPoints, bool hasBoots, bool submerged, out int textScale)
    {
        Rectangle bar = Bar(v);
        int s = Scale(v);
        int top = bar.Top;
        if (!creative || armorPoints > 0 || hasBoots) top = Math.Min(top, bar.Top - 10 * s);
        if (armorPoints > 20) top = Math.Min(top, bar.Top - 20 * s);
        if (!creative && submerged) top = Math.Min(top, BreathHud.Bounds(v, armorPoints).Top);
        textScale = s;
        while (textScale > 1 && Math.Max(0, characters * 6 - 1) * textScale + 8 > v.Width) textScale--;
        int width = Math.Max(0, characters * 6 - 1) * textScale;
        int height = 7 * textScale;
        int x = Math.Clamp(bar.Center.X - width / 2, 4, Math.Max(4, v.Width - width - 4));
        int y = Math.Max(2, top - height - 4 * s);
        return new(x, y, width, height);
    }
    internal static int NotificationMaxChars(Viewport v, int textScale)
        => Math.Max(1, (v.Width - 23 * textScale) / (6 * textScale));
    internal static Rectangle NotificationBox(Viewport v, int maxCharacters, int lineCount, out Point textOrigin, out int textScale)
    {
        textScale = v.Width >= 900 ? 2 : 1;
        lineCount = Math.Max(1, lineCount);
        maxCharacters = Math.Max(1, maxCharacters);
        int textWidth = (maxCharacters * 6 - 1) * textScale;
        int textHeight = (7 + (lineCount - 1) * 10) * textScale;
        int leftPad = 6 * textScale, rightPad = 5 * textScale, padY = 4 * textScale;
        int margin = 6 * textScale;
        int width = Math.Min(v.Width - margin * 2, textWidth + leftPad + rightPad);
        int height = Math.Min(v.Height - margin * 2, textHeight + padY * 2);
        textOrigin = new(v.X + margin + leftPad, v.Y + margin + padY);
        return new(v.X + margin, v.Y + margin, width, height);
    }
}
// Original procedural hotbar and corner-bracket selection artwork.
internal sealed class ClassicHudGraphics:IDisposable
{
    internal readonly Texture2D Bar,Selection;
    internal readonly BlendState CrosshairBlend=new(){ColorSourceBlend=Blend.InverseDestinationColor,ColorDestinationBlend=Blend.InverseSourceColor,AlphaSourceBlend=Blend.Zero,AlphaDestinationBlend=Blend.One};
    internal ClassicHudGraphics(GraphicsDevice device)
    {
        Bar=MdsmUiStyle.Hotbar(device);
        var frame=new Color[24*24];for(int y=0;y<24;y++)for(int x=0;x<24;x++)
        {int edge=Math.Min(Math.Min(x,23-x),Math.Min(y,23-y));bool corner=(x<6||x>17)&&(y<6||y>17);frame[y*24+x]=corner&&edge<2?MdsmUiStyle.Accent:Color.Transparent;}
        Selection=new(device,24,24);Selection.SetData(frame);
    }
    public void Dispose(){Bar.Dispose();Selection.Dispose();CrosshairBlend.Dispose();}
}
