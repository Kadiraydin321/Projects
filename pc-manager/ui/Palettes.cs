namespace PCManager {
    sealed class ThemePalette {
        public string Id, Backdrop, Surface, Input, Edge, Ink, Muted, Accent, Soft, Hover, Primary, PrimaryText, Header, AltRow, GridLine, Good, Bad, QuietInk, QuietSurface, Focus;
    }
    sealed partial class Screen {
        static readonly ThemePalette Light=new ThemePalette{
            Id="light",Backdrop="#F1F5F4",Surface="#FFFFFF",Input="#F7FAF9",Edge="#D6E2DF",
            Ink="#142B2A",Muted="#47615F",Accent="#086459",Soft="#DDF2ED",Hover="#F0F7F5",
            Primary="#096A5D",PrimaryText="#FFFFFF",Header="#EAF3F0",AltRow="#F6FAF9",GridLine="#E2EBE8",Good="#14613D",Bad="#A72B31",QuietInk="#5B6D6A",QuietSurface="#EBF1EF",Focus="#006959"
        };
        static readonly ThemePalette Dark=new ThemePalette{
            Id="dark",Backdrop="#101719",Surface="#182326",Input="#111C1F",Edge="#3A4C50",
            Ink="#EFF8F6",Muted="#BDD0CC",Accent="#92E2D0",Soft="#213E3B",Hover="#253437",
            Primary="#91E1CF",PrimaryText="#102723",Header="#223235",AltRow="#1C292C",GridLine="#334347",Good="#8BE3AE",Bad="#FFA3A9",QuietInk="#A9BCB9",QuietSurface="#29383B",Focus="#B3F2E4"
        };
        ThemePalette Palette=>theme.SelectedIndex==1?Dark:Light;
    }
}
