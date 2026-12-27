using System.Collections.Generic;
using UnityEngine;

internal static class BowlGraphics
{
    // Architecture uses 0–31 and 108–119. The intervening swatches are
    // grouped by garment, skin, hair, trousers and seats for the crowd.
    public static Texture2D Palette()
    {
        var pixels = new Color32[256];
        Set(pixels, 0, new[] {
            0x706f6a,0x4d5457,0x101b25,0x817e75,0x203d47,0x53636a,0xa2a7a5,0x738189,
            0x697880,0x3e4b52,0x192d3a,0x335968,0x5a737c,0x956f51,0x131d2b,0x273843,
            0xafa17e,0x9c865e,0xb9c8c9,0x273642,0x484944,0x327a7d,0x597982,0x585a64,
            0xbecec5,0xc2a47f,0x71b9b4,0xb6efda,0xefbd78,0xffefd1,0xe8ffff,0xd6b885 });
        Set(pixels, 32, new[] {
            0x354a56,0x4d586d,0x244953,0x37444d,0x566779,0x809598,0x555960,0x34404d,
            0x586b73,0x9ca6a5,0x53667c,0xab9184,0x3d474f,0x80655d,0x394456,0x726e70,
            0xa87059,0x613d4e,0x794950,0xa85b4c,0x60645b,0xb39b71,0x7e8590,0x37424b,
            0x465951,0xc0baac,0xaeb6b3,0x90857e,0x338d7c,0x216951,0xafa9a1,0x5e6e7d });
        Set(pixels, 64, new[] {0xae7658,0xc68e69,0x965e45,0xddac86,0x754c39,0xcd9675,0x9a6a55,0x67493d});
        Set(pixels, 72, new[] {0x322c29,0x594839,0x746454,0x302b2c,0x846f56,0xb09874});
        Set(pixels, 78, new[] {0x3c4247,0x373b45,0x42505f,0x534e50,0x566575,0x404b50});
        Set(pixels, 84, new[] {0x255960,0x357476,0x243e4b,0x3b666e,0x4a7073,0x33575b,0x617c7e,0x2c5258});
        Set(pixels, 92, new[] {
            0x147863,0x23987d,0xdde5d2,0xd75846,0xf08b68,0x1d5263,0x153c48,0xc6c9c1,
            0x242f37,0x566771,0x25716c,0x588c89,0x182f40,0x9e705a,0xf08c36,0xe3d89e });
        Set(pixels, 108, new[] {
            0x797770,0x6d6e67,0x62625e,0x686870,0x8d8880,0x525650,0x64665f,0x3e4340,
            0x353b3b,0x222a2a,0x424844,0x727672 });
        // Tunnel floor swatches retain the original apron colors outside daylight.
        pixels[120]=pixels[20]; pixels[121]=pixels[15]; pixels[122]=pixels[100];
        for (int i=128; i<192; i++) pixels[i]=pixels[64+(i-128)%8];
        var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { name = "Grandstand swatches", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(pixels); tex.Apply(false, true);
        return tex;
    }

    static void Set(Color32[] pixels, int index, int[] rgb)
    {
        foreach (var c in rgb) pixels[index++] = ColorOf(c);
    }
    static Color32 ColorOf(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    // Tiled samples carry broad trowel mottling and finer mineral aggregate.
    // Filtering and mipmaps suppress surface grain at broadcast distance.
    public static Texture2D FinishDetail()
    {
        const int size = 128;
        var pixels = new Color32[size * size];
        var random = new System.Random(5387);
        var coarse = NoiseGrid(8,random);
        var fine = NoiseGrid(33,random);
        for (int y=0; y<size; y++)
        for (int x=0; x<size; x++)
        {
            float u = x/(float)size, v = y/(float)size;
            float mottling = Sample(coarse,u,v)*.72f + Sample(fine,u,v)*.28f;
            float aggregate = Sample(fine,u,v)*.53f + (float)random.NextDouble()*.47f;
            pixels[y*size+x] = new Color32((byte)(mottling*255),(byte)(aggregate*255),128,255);
        }
        var detail = new Texture2D(size,size,TextureFormat.RGBA32,true,true) {
            name = "Trowelled and rolled surface finish", wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear, anisoLevel = 4
        };
        detail.SetPixels32(pixels);
        detail.Apply(true,true);
        return detail;
    }

    static float[,] NoiseGrid(int size, System.Random random)
    {
        var grid = new float[size,size];
        for (int x=0; x<size; x++)
        for (int y=0; y<size; y++) grid[x,y] = (float)random.NextDouble();
        return grid;
    }

    static float Sample(float[,] grid, float u, float v)
    {
        int size=grid.GetLength(0);
        float x=u*size, y=v*size;
        int i=(int)x, j=(int)y, a=(i+1)%size, b=(j+1)%size;
        float s=x-i, t=y-j;
        s=s*s*(3f-2f*s);
        t=t*t*(3f-2f*t);
        return Mathf.Lerp(Mathf.Lerp(grid[i,j],grid[a,j],s),Mathf.Lerp(grid[i,b],grid[a,b],s),t);
    }

    // Original 5x7 lettering, drawn directly into the LED atlas at startup.
    static readonly Dictionary<char, string> alphabet = new Dictionary<char, string> {
        {'A',"0E11111F111111"},{'B',"1E11111E11111E"},{'C',"0F10101010100F"},
        {'D',"1E11111111111E"},{'E',"1F10101E10101F"},{'F',"1F10101E101010"},
        {'G',"0F10101311110F"},{'H',"1111111F111111"},{'I',"0E04040404040E"},
        {'J',"0702020212120C"},{'K',"11121418141211"},{'L',"1010101010101F"},
        {'M',"111B1515111111"},{'N',"11191915131311"},{'O',"0E11111111110E"},
        {'P',"1E11111E101010"},{'Q',"0E11111115120D"},{'R',"1E11111E141211"},
        {'S',"0F10100E01011E"},{'T',"1F040404040404"},{'U',"1111111111110E"},
        {'V',"11111111110A04"},{'W',"11111115151B11"},{'X',"11110A040A1111"},
        {'Y',"11110A04040404"},{'Z',"1F01020408101F"},{'0',"0E11131519110E"},
        {'1',"040C040404040E"},{'2',"0E11010204081F"},{'3',"1E01010E01011E"},
        {'4',"02060A121F0202"},{'5',"1F10101E01011E"},{'6',"0608101E11110E"},
        {'7',"1F010204080808"},{'8',"0E11110E11110E"},{'9',"0E11110F01020C"},
        {':',"00000400040000"},{'/',"01020204080810"},
        // (v6 Phase 4: the ads' and the platform's lines, "prompteleven.com", "Banking, simply")
        {'.',"000000000C0C00"},{',',"000000000C0408"},{'-',"0000000E000000"}
    };

    public static int Row(char ch, int row)
    {
        if (!alphabet.TryGetValue(ch, out string glyph)) return 0;
        return Hex(glyph[2 * row]) * 16 + Hex(glyph[2 * row + 1]);
    }

    static int Hex(char c) => c <= '9' ? c - '0' : c - 'A' + 10;

    // Four custom woven emblems. Tile coordinates are inset on the cloth mesh
    // so filtered texels from adjacent colors never bleed into a flag edge.
    // the cloths drawn, redrawn for a match of this platform's teams (v6 Phase 4; kam, 2026-12-09:
    // "The two teams playing (Recommended)")
    static readonly List<Texture2D> cloths = new List<Texture2D>();

    public static Texture2D SupporterCloth(bool daylight = false)
    {
        var tex = new Texture2D(512, 512, TextureFormat.RGBA32, true) {
            name = "Supporters' sewn banners", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear, anisoLevel = 4
        };
        tex.SetPixels32(ClothPixels("ATLAS", "NOVA", daylight)); tex.Apply(true, false);
        cloths.Add(tex);
        return tex;
    }

    /// <summary>The supporters' flags redrawn for the two sides playing: each end's crest (the
    /// sides' crests as they now stand) and its short name; a clip's Atlas FC and Nova United when
    /// none is named.</summary>
    public static void RedrawCloths(string home, string away)
    {
        var pixels = ClothPixels(Banner(home, "ATLAS"), Banner(away, "NOVA"));
        foreach (var tex in cloths)
        {
            if (!tex) continue;
            tex.SetPixels32(pixels); tex.Apply(true, false);
        }
    }

    static string Banner(string name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        var upper = name.Trim().ToUpperInvariant();
        var keep = new System.Text.StringBuilder();
        foreach (char c in upper) keep.Append(alphabet.ContainsKey(c) || c == ' ' ? c : ' ');
        return keep.ToString().Trim();
    }

    static Color32[] ClothPixels(string home, string away, bool daylight = false)
    {
        const int tileWidth = 256, tileHeight = 128, width = tileWidth * 2;
        var pixels = new Color32[width * width];
        Color32 emerald = ColorOf(0x186b59), mint = ColorOf(0x9ebea9), ivory = ColorOf(0xd3ccae);
        Color32 navy = ColorOf(0x203840), scarlet = ColorOf(0xc94e3e);
        var atlasCrest=AthleteAppearance.CrestTexture(true);
        var novaCrest=AthleteAppearance.CrestTexture(false);
        for (int k = 0; k < 8; k++)
        for (int y = 0; y < tileHeight; y++)
        for (int x = 0; x < tileWidth; x++)
        {
            float u = (x + .5f) / tileWidth, v = (y + .5f) / tileHeight;
            float cx = u - .5f, cy = v - .5f;
            Color32 c;
            if (k >= 4)
            {
                // Rail artwork is proportioned for a long horizontal drape.
                // Flying flags above use their own shorter, deeper designs.
                int design = k - 4;
                c = design == 2 ? navy : design == 3 ? ivory : emerald;
                float border = Mathf.Min(v,1-v);
                if (design == 0)
                {
                    if (border < .108f || Mathf.Abs(u-.16f)<.016f || Mathf.Abs(u-.84f)<.016f) c = navy;
                    if (Mathf.Abs(border-.11f) < .011f) c = ivory;
                }
                else if (design == 1)
                {
                    float end = Mathf.Min(u,1-u);
                    if (end < .18f && ((int)(u*24)+(int)(v*6))%2 == 0) c = mint;
                    if (Mathf.Abs(end-.182f)<.01f) c = ivory;
                }
                else if (design == 2)
                {
                    if (border < .08f || (u+.108f*v) < .17f || u+.108f*v > .94f) c = scarlet;
                    if (border > .085f && border < .12f) c = ivory;
                }
                else
                {
                    if (Mathf.Abs(cx) > .41f || border<.085f) c = emerald;
                    if (Mathf.Abs(Mathf.Abs(cx)-.388f)<.006f) c=navy;
                }
            }
            else if (k == 0)
            {
                c = emerald;
                if (v < .19f || v > .81f) c = navy;
                if (Mathf.Abs(v - .21f) < .011f || Mathf.Abs(v - .79f) < .011f) c = ivory;
                float shield = .138f * Mathf.Clamp01((cy + .31f) / .15f);
                if ((!atlasCrest || !atlasCrest.isReadable) && Mathf.Abs(cx) < shield && cy < .28f)
                {
                    c = ivory;
                    float mountain = .18f - Mathf.Abs(cx) * 2.44f;
                    if (cy < mountain && cy > mountain - .14f) c = navy;
                }
            }
            else if (k == 1)
            {
                int col = Mathf.FloorToInt(u * 6), row = Mathf.FloorToInt(v * 4);
                c = ((col + row) & 1) == 0 ? mint : emerald;
            }
            else if (k == 2)
            {
                float stripe = Mathf.Repeat(u * .94f + v * .61f, 1f);
                c = stripe < .16f ? navy : stripe < .26f ? ivory : scarlet;
                if (stripe > .958f) c = ivory;
            }
            else
            {
                c = (Mathf.Abs(cx) < .16f || Mathf.Abs(cx) > .42f) ? emerald : ivory;
                if (Mathf.Abs(Mathf.Abs(cx) - .19f) < .016f) c = navy;
            }
            pixels[(k / 2 * tileHeight + y) * width + k % 2 * tileWidth + x] = c;
        }
        PrintClubCrest(atlasCrest,pixels,0,tileWidth,tileHeight,width);
        PrintClubCrest(novaCrest,pixels,2,tileWidth,tileHeight,width);
        string[] groups = { home, "HOME END", away, "NORTH" };
        for (int k=0; k<groups.Length; k++)
        {
            int tile = k+4;
            int center=(tile%2)*tileWidth+tileWidth/2;
            int baseLine=(tile/2)*tileHeight+40;
            // (a long name in narrower letters, never past its tile; vexus-player's f32a357 ribbon by daylight)
            int sx = Mathf.Clamp(232 / Mathf.Max(1, groups[k].Length * 6), 2, k==1||k==2 ? 4 : 5);
            if (daylight)
                StampRibbon(pixels,width,groups[k],baseLine,k==1 ? 2.38f : 3.28f,k==3 ? navy : ivory,center,6.1f,3.8f);
            else Stamp(pixels,width,groups[k],center,baseLine, sx,7,k==3 ? navy : ivory);
        }
        // Light catches the thread pattern and folded hem across the print.
        // Bake both into the atlas so no extra sampling is needed on the flags.
        for (int y=0; y<width; y++)
        for (int x=0; x<width; x++)
        {
            int column = x%tileWidth, row = y%tileHeight;
            int edge = Mathf.Min(Mathf.Min(column,tileWidth-1-column),Mathf.Min(row,tileHeight-1-row));
            float weave = .965f+.035f*((x+(y&1)*2)%4)/3f;
            if (edge < 6) weave *= .9f;
            if (edge == 7 && (x+y)%5 < 3) weave += .09f;
            int at = y*width+x;
            Color32 c = pixels[at];
            pixels[at] = new Color32((byte)Mathf.Min(255f,c.r*weave),(byte)Mathf.Min(255f,c.g*weave),
                (byte)Mathf.Min(255f,c.b*weave),255);
        }
        return pixels;
    }

    static void PrintClubCrest(Texture2D crest,Color32[] pixels,int tile,int tileWidth,int tileHeight,int stride)
    {
        if (!crest || !crest.isReadable) return;
        // The large flag mesh is twice as wide as it is tall, like its tile.
        // Print in a square region so the embroidered shield keeps its proportions.
        int extent=(int)(tileHeight*.70f);
        int left=(tile%2)*tileWidth+(tileWidth-extent)/2;
        int bottom=(tile/2)*tileHeight+(tileHeight-extent)/2;
        for (int y=0; y<extent; y++)
        for (int x=0; x<extent; x++)
        {
            Color sample=crest.GetPixelBilinear((x+.5f)/extent,(y+.5f)/extent);
            int i=(bottom+y)*stride+left+x;
            pixels[i]=Color.Lerp(pixels[i],sample,sample.a*.94f);
        }
    }

    static void Stamp(Color32[] pixels, int width, string text, int center, int y0, int sx, int sy, Color32 ink)
    {
        int x0 = center - (text.Length*6-1)*sx/2;
        foreach (char ch in text)
        {
            for (int row=0; row<7; row++)
            {
                int mask = Row(ch,row);
                for (int col=0; col<5; col++)
                {
                    if ((mask & (16>>col)) == 0) continue;
                    for (int dy=0; dy<sy; dy++)
                    for (int dx=0; dx<sx; dx++)
                        pixels[(y0+(6-row)*sy+dy)*width+x0+col*sx+dx] = ink;
                }
            }
            x0+=6*sx;
        }
    }

    // Original geometric lettering for long fascia panels. Each two digits
    // place a stroke endpoint on a six-unit by eight-unit letter grid.
    static readonly Dictionary<char,string> ribbonLetters = new Dictionary<char,string> {
        {'A',"003860 1353"}, {'B',"00084867654303 4362614000"},
        {'C',"6758180701105061"}, {'D',"00083867613000"},
        {'E',"68080060 0444"}, {'F',"680800 0444"},
        {'G',"67581807011050616333"}, {'H',"0008 6068 0464"},
        {'I',"3830"}, {'L',"080060"}, {'M',"0008346860"},
        {'N',"00086068"}, {'O',"185867615010010718"},
        {'P',"00084867654303"}, {'R',"00084867654303 4360"},
        {'S',"675818070514546361501001"}, {'T',"0868 3830"}, {'U',"080110506168"},
        {'V',"083068"},
        {'Y',"083468 3430"}, {'0',"185867615010010718"}, {'1',"173830 1060"}
    };

    static void StampRibbon(Color32[] pixels, int width, string text, int y, float unitWidth, Color32 ink,
        float center = -1, float unitHeight = 4.38f, float radius = 2.46f)
    {
        float left = (center < 0 ? width*.5f : center) - (text.Length*8.6f-2.6f)*unitWidth*.5f;
        foreach (char letter in text)
        {
            if (ribbonLetters.TryGetValue(letter,out string glyph))
            {
                foreach (string path in glyph.Split(' '))
                for (int i=2;i<path.Length;i+=2)
                {
                    Vector2 a = new Vector2(left + (path[i-2]-'0')*unitWidth,y + (path[i-1]-'0')*unitHeight);
                    Vector2 b = new Vector2(left + (path[i]-'0')*unitWidth,y + (path[i+1]-'0')*unitHeight);
                    PaintRibbonStroke(pixels,width,a,b,ink,radius);
                }
            }
            left += 8.6f*unitWidth;
        }
    }

    static void PaintRibbonStroke(Color32[] pixels, int width, Vector2 a, Vector2 b, Color32 ink, float radius)
    {
        const float edge = .7f;
        var stroke = b-a;
        float inverseLength = 1f/stroke.sqrMagnitude;
        for (int row=Mathf.FloorToInt(Mathf.Min(a.y,b.y)-radius-edge); row<=Mathf.CeilToInt(Mathf.Max(a.y,b.y)+radius+edge); row++)
        for (int col=Mathf.FloorToInt(Mathf.Min(a.x,b.x)-radius-edge); col<=Mathf.CeilToInt(Mathf.Max(a.x,b.x)+radius+edge); col++)
        {
            Vector2 sample = new Vector2(col+.5f,row+.5f)-a;
            float distance = (sample-stroke*Mathf.Clamp01(Vector2.Dot(sample,stroke)*inverseLength)).magnitude;
            float coverage = Mathf.Clamp01((radius+edge-distance)/(2f*edge));
            int at = row*width+col;
            pixels[at] = Color32.Lerp(pixels[at],ink,coverage);
        }
    }

    public static Texture2D Ribbons(bool blueHour, bool daylight = false)
    {
        const int width = 768, band = 64;
        // (the pitch-side boards' four, the supporters' band's four, the VIP band's four: kam, 2026-12-10)
        const int bands = PerimeterAds.Bands;
        var pixels = new Color32[width*band*bands];
        int[] bg = blueHour ? new[] {0x15282f,0x182231,0x1b2932,0x182231} : new[] {0x164f4c,0x233446,0xc4b99a,0x303e40};
        int[] fg = blueHour ? new[] {0x9ebcb6,0xbdc7d0,0xb0bebf,0xa2b6bd} : new[] {0xdde5cd,0xf1c38e,0x233d47,0xafcfbe};
        int[] details = blueHour ? new[] {0x223940,0x283748,0x2e454b,0x273a48} : new[] {0x286b60,0x374b5b,0xb1a98e,0x526b62};
        string[] words = blueHour ? new[] {"VEXUS","ATLAS FC","NORTH STAND","NOVA UNITED"} :
            new[] {"VEXUS","MATCHDAY","GROUND 01","FOOTBALL PROMPT"};
        for (int b8=0;b8<bands;b8++)
        {
            int k=b8%4;
            int y0=b8*band;
            var baseInk=ColorOf(bg[k]);
            var accent=ColorOf(details[k]);
            for (int y=0; y<band; y++)
            for (int x=0; x<width; x++)
            {
                float t = (x + .47f*y)/width;
                bool edge = y <= 3 || y >= band-4;
                bool motif;
                if (k == 0) motif = t < .24f && (x+y/2)%47<8 || t>.77f && (x+y/2)%47<8;
                else if (k == 1) motif = (t<.25f || t>.76f) && Mathf.Abs((x/2+y)%46-23)<5;
                else if (k == 2) motif = t<.14f || t>.90f || edge;
                else motif = (t<.20f || t>.84f) && (x / 11 + y / 11) % 2 == 0;
                pixels[(y0+y)*width+x] = motif||edge ? accent : baseInk;
            }
            StampRibbon(pixels,width,words[k],y0+14,k==3 ? 4.32f : 5.72f,ColorOf(fg[k]),radius:daylight ? 3.74f : 2.46f);
        }
        var tex = new Texture2D(width,band*bands,TextureFormat.RGBA32,true) {
            name="Perimeter LED artwork",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,anisoLevel=4
        };
        // (kept readable: the pitch-side ads are drawn on it as the match plays, v6 Phase 4)
        tex.SetPixels32(pixels); tex.Apply(true,false);
        PerimeterAds.Adopt(tex);
        return tex;
    }
}
