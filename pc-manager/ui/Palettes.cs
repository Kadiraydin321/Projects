namespace PCManager {
    sealed class ThemePalette {
        public string Id, Backdrop, Surface, Input, Edge, Ink, Muted, Accent, Soft, Hover, Primary, PrimaryText, Header, AltRow, GridLine, Good, Bad, QuietInk, QuietSurface, Focus;
    }
    sealed partial class Screen {
        static readonly ThemePalette Light=new ThemePalette{
            Id="light",Backdrop="#EEF3F9",Surface="#FFFFFF",Input="#F7F9FD",Edge="#DCE5F0",
            Ink="#172741",Muted="#536582",Accent="#2456D9",Soft="#E9F0FF",Hover="#F2F6FD",
            Primary="#2456D9",PrimaryText="#FFFFFF",Header="#ECF2FA",AltRow="#F6F8FD",GridLine="#E4ECF7",Good="#14613D",Bad="#A72B31",QuietInk="#586982",QuietSurface="#EAF0F7",Focus="#1645B6"
        };
        static readonly ThemePalette Dark=new ThemePalette{
            Id="dark",Backdrop="#0B1321",Surface="#121E30",Input="#0C1727",Edge="#2C3F58",
            Ink="#F0F5FF",Muted="#B5C5DB",Accent="#94C4FF",Soft="#213B60",Hover="#1B2B43",
            Primary="#A0C9FF",PrimaryText="#0D1A2D",Header="#172941",AltRow="#162438",GridLine="#263850",Good="#8BE3AE",Bad="#FFA3A9",QuietInk="#ACBCD2",QuietSurface="#1B2B40",Focus="#C4E0FF"
        };
        ThemePalette Palette=>theme.SelectedIndex==1?Dark:Light;
    }
}
