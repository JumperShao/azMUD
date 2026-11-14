using SkiaSharp;

namespace IconRender;

/// <summary>
/// The app icons, drawn on a 1024-unit canvas. Each fills Apple's icon grid: an 824-unit superellipse (n = 5) centred on
/// the canvas, with a soft shadow below it. Every icon has a large drawing and, where its large drawing is too detailed
/// to read under 64 px, a small one (see <see cref="IconDesign.SmallBelow"/>).
/// </summary>
internal static class Designs
{
    public static IReadOnlyList<IconDesign> All { get; } =
    [
        new("classic", "Classic Refined", "The zMUD gold tile, refreshed", Classic, ClassicSmall),
        new("soft", "Soft Terminal", "[azMUD] above a prompt, in soft navy and amber", Soft, SoftAz),
        new("az", "[az]", "The az monogram in brackets", SoftAz, null),
        new("prompt", "Prompt az", "az typed at the prompt, under lines of MUD output", Prompt, PromptSmall),
        new("wave", "azMUD Wave", "The wordmark between two sweeping arcs", Wave, WaveSmall),
        new("terminalz", "Terminal Z", "A terminal window with a Z in front of it", TerminalZ, TerminalZSmall),
    ];

    // ------------------------------------------------------------------ colours

    private static readonly SKColor SoftTop = SKColor.Parse("#2E4379");
    private static readonly SKColor SoftBottom = SKColor.Parse("#0E1628");
    private static readonly SKColor Teal = SKColor.Parse("#3FA7C9");
    private static readonly SKColor Amber = SKColor.Parse("#F4B63F");
    private static readonly SKColor Paper = SKColor.Parse("#EAF0FA");
    private static readonly SKColor Mist = SKColor.Parse("#B8C4DA");
    private static readonly SKColor AnsiGreen = SKColor.Parse("#6FD3A5");
    private static readonly SKColor AnsiBlue = SKColor.Parse("#7FA8FF");
    private static readonly SKColor Yellow = SKColor.Parse("#FFC814");
    private static readonly SKColor White = SKColor.Parse("#F2F5FB");

    // ------------------------------------------------------------------ fonts

    private static readonly string FontDir = Path.Combine(Paths.IconDir, "fonts");
    private static readonly SKTypeface SemiBold = SKTypeface.FromFile(Path.Combine(FontDir, "Manrope-SemiBold.ttf"));
    private static readonly SKTypeface ExtraBold = SKTypeface.FromFile(Path.Combine(FontDir, "Manrope-ExtraBold.ttf"));

    // ------------------------------------------------------------------ the icons

    /// <summary>Soft Terminal: <c>[azMUD]</c> with a prompt below, in the current icon's navy, amber and white.</summary>
    private static void Soft(SKCanvas c)
    {
        Tile(c, SoftGround);
        Shadowed(c, () =>
        {
            using var bracket = Stroke(Mist.WithAlpha(190), 16, SKStrokeCap.Butt);
            bracket.StrokeJoin = SKStrokeJoin.Miter;
            c.DrawPath(Polyline((232, 352), (194, 352), (194, 536), (232, 536)), bracket);
            c.DrawPath(Polyline((792, 352), (830, 352), (830, 536), (792, 536)), bracket);
            Wordmark(c, SemiBold, 150, 512, 492, ("az", Paper), ("MUD", Amber));
            using var chevron = Stroke(Amber, 24);
            c.DrawPath(Polyline((268, 586), (342, 628), (268, 670)), chevron);
            using var cursor = Stroke(Paper.WithAlpha(242), 24);
            c.DrawLine(388, 670, 466, 670, cursor);
        });
    }

    /// <summary><c>[az]</c>: Soft Terminal's small size, and an icon of its own.</summary>
    private static void SoftAz(SKCanvas c)
    {
        Tile(c, SoftGround);
        Shadowed(c, () =>
        {
            using var bracket = Stroke(Mist.WithAlpha(205), 44, SKStrokeCap.Butt);
            bracket.StrokeJoin = SKStrokeJoin.Miter;
            c.DrawPath(Polyline((306, 322), (252, 322), (252, 702), (306, 702)), bracket);
            c.DrawPath(Polyline((718, 322), (772, 322), (772, 702), (718, 702)), bracket);
            Wordmark(c, ExtraBold, 320, 512, 626, ("a", Paper), ("z", Amber), tracking: -8);
        });
    }

    /// <summary>Prompt az: the current icon's output lines, with <c>az_</c> typed at the prompt.</summary>
    private static void Prompt(SKCanvas c)
    {
        Tile(c, SoftGround);
        OutputLines(c);
        Shadowed(c, () =>
        {
            using var font = new SKFont(ExtraBold, 290);
            using var paint = Fill(Amber);
            c.DrawText("az", 236, 744, SKTextAlign.Left, font, paint);
            var end = 236 + font.MeasureText("az");
            using var cursor = Fill(Paper.WithAlpha(242));
            c.DrawRoundRect(new SKRect(end + 34, 700, end + 194, 744), 12, 12, cursor);
        });
    }

    /// <summary>Prompt az's small size: <c>az_</c> alone, enlarged.</summary>
    private static void PromptSmall(SKCanvas c)
    {
        Tile(c, SoftGround);
        Shadowed(c, () =>
        {
            using var font = new SKFont(ExtraBold, 380);
            var text = font.MeasureText("az");
            const float gap = 40, cursorWidth = 196, cursorHeight = 58;
            var left = 512 - (text + gap + cursorWidth) / 2;
            const float baseline = 612;
            using var paint = Fill(Amber);
            c.DrawText("az", left, baseline, SKTextAlign.Left, font, paint);
            using var cursor = Fill(Paper.WithAlpha(242));
            var x = left + text + gap;
            c.DrawRoundRect(new SKRect(x, baseline - cursorHeight, x + cursorWidth, baseline), 16, 16, cursor);
        });
    }

    /// <summary>Classic Refined: the zMUD gold tile, with a slanted blue Z and the wordmark across it.</summary>
    private static void Classic(SKCanvas c)
    {
        Tile(c, GoldGround);
        ClassicZ(c, 1f);
        Shadowed(c, () =>
        {
            Slanted(c, 512, 600, () =>
                Wordmark(c, ExtraBold, 196, 512, 600, ("az", SKColor.Parse("#1E46E0")), ("MUD", SKColor.Parse("#0B1330")),
                    outline: (SKColor.Parse("#FFF2C2"), 26)));
        }, dy: 8, blur: 8, colour: SKColor.Parse("#6B3E00").WithAlpha(110));
    }

    /// <summary>Classic Refined's small size: the Z alone.</summary>
    private static void ClassicSmall(SKCanvas c)
    {
        Tile(c, GoldGround);
        ClassicZ(c, 1.06f);
    }

    /// <summary>azMUD Wave: the slanted wordmark between a gold arc above and a blue one below.</summary>
    private static void Wave(SKCanvas c)
    {
        Tile(c, MidnightGround);
        Shadowed(c, () =>
        {
            Crescent(c, (300, 452), (884, 520), ((420, 290), (850, 230)), ((800, 330), (470, 352)), Gold());
            Crescent(c, (166, 598), (770, 638), ((150, 790), (580, 790)), ((540, 712), (250, 700)), BlueSweep());
            Slanted(c, 512, 578, () => Wordmark(c, ExtraBold, 188, 512, 578, ("az", White), ("MUD", Yellow)));
        });
    }

    /// <summary>azMUD Wave's small size: <c>az</c> between the two arcs.</summary>
    private static void WaveSmall(SKCanvas c)
    {
        Tile(c, MidnightGround);
        Shadowed(c, () =>
        {
            Crescent(c, (270, 360), (850, 430), ((380, 170), (820, 120)), ((770, 240), (440, 250)), Gold());
            Crescent(c, (180, 660), (820, 700), ((170, 880), (640, 880)), ((600, 790), (270, 770)), BlueSweep());
            Slanted(c, 512, 640, () => Wordmark(c, ExtraBold, 360, 512, 640, ("a", White), ("z", Yellow), tracking: -6));
        });
    }

    /// <summary>Terminal Z: a glowing terminal window with a prompt, and a blue Z in front of its corner.</summary>
    private static void TerminalZ(SKCanvas c) => DrawTerminalZ(c, small: false);

    private static void TerminalZSmall(SKCanvas c) => DrawTerminalZ(c, small: true);

    private static void DrawTerminalZ(SKCanvas c, bool small)
    {
        Tile(c, MidnightGround);
        var window = small ? new SKRect(170, 190, 770, 650) : new SKRect(180, 200, 760, 640);
        var border = small ? 34f : 16f;
        var radius = small ? 64f : 44f;
        using (var body = Fill(SKColor.Parse("#06163A").WithAlpha(220)))
            c.DrawRoundRect(window, radius, radius, body);
        using (var glow = Stroke(SKColor.Parse("#2E8BFF").WithAlpha(170), border + 14, SKStrokeCap.Butt))
        {
            glow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16);
            c.DrawRoundRect(window, radius, radius, glow);
        }
        using (var edge = Stroke(SKColor.Parse("#3B97FF"), border, SKStrokeCap.Butt))
            c.DrawRoundRect(window, radius, radius, edge);
        if (!small)
        {
            using var bar = Stroke(SKColor.Parse("#2E8BFF").WithAlpha(110), 6, SKStrokeCap.Butt);
            c.DrawLine(window.Left, 292, window.Right, 292, bar);
            foreach (var (x, colour) in new[] { (242f, "#FF5F57"), (300f, "#FEBC2E"), (358f, "#28C840") })
            {
                using var light = Fill(SKColor.Parse(colour));
                c.DrawCircle(x, 246, 20, light);
            }
        }
        Shadowed(c, () =>
        {
            using var prompt = Stroke(Yellow, small ? 56 : 32);
            if (small)
            {
                c.DrawPath(Polyline((262, 300), (382, 372), (262, 444)), prompt);
                c.DrawLine(436, 444, 556, 444, prompt);
            }
            else
            {
                c.DrawPath(Polyline((252, 386), (334, 436), (252, 486)), prompt);
                c.DrawLine(376, 486, 470, 486, prompt);
            }
        });
        // the Z, slanted, in front of the window's bottom-right corner
        var z = small
            ? ZPath(520, 480, 880, 860, 92)
            : ZPath(566, 530, 862, 836, 70);
        Shadowed(c, () =>
        {
            c.Save();
            var pivot = small ? new SKPoint(700, 670) : new SKPoint(700, 680);
            c.Translate(pivot.X, pivot.Y);
            c.Skew(-0.2f, 0);
            c.Translate(-pivot.X, -pivot.Y);
            using var fill = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, z.Bounds.Top), new SKPoint(0, z.Bounds.Bottom),
                    [SKColor.Parse("#5AB6FF"), SKColor.Parse("#1543E0")], SKShaderTileMode.Clamp),
            };
            c.DrawPath(z, fill);
            using var rim = Stroke(SKColor.Parse("#A9D6FF").WithAlpha(120), 6);
            rim.StrokeJoin = SKStrokeJoin.Round;
            c.DrawPath(z, rim);
            c.Restore();
        }, dy: 14, blur: 16, colour: SKColor.Parse("#000814").WithAlpha(170));
    }

    // ------------------------------------------------------------------ parts

    /// <summary>The current icon's three lines of "MUD output" in ANSI colours.</summary>
    private static void OutputLines(SKCanvas c)
    {
        (float X0, float X1, float Y, SKColor Colour, byte Alpha)[] rows =
        [
            (253, 403, 300, AnsiGreen, 242), (469, 683, 300, Mist, 140),
            (253, 543, 384, Mist, 140), (609, 743, 384, AnsiBlue, 217),
            (253, 335, 468, Amber, 217), (401, 603, 468, Mist, 140),
        ];
        foreach (var (x0, x1, y, colour, alpha) in rows)
        {
            using var paint = Stroke(colour.WithAlpha(alpha), 34);
            c.DrawLine(x0, y, x1, y, paint);
        }
    }

    /// <summary>Classic Refined's slanted blue Z, with a dark rim and a gold-tinted shadow.</summary>
    private static void ClassicZ(SKCanvas c, float scale)
    {
        var z = ZuggsoftZ();
        c.Save();
        c.Translate(512, 515);
        c.Scale(scale);
        c.Skew(-0.22f, 0);
        c.Translate(-512, -515);
        Shadowed(c, () =>
        {
            using var fill = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, 212), new SKPoint(0, 818),
                    [SKColor.Parse("#4F8FFF"), SKColor.Parse("#1D4FE6"), SKColor.Parse("#0B2FB0")], [0, 0.55f, 1],
                    SKShaderTileMode.Clamp),
            };
            c.DrawPath(z, fill);
            using var rim = Stroke(SKColor.Parse("#0A1F78"), 14);
            rim.StrokeJoin = SKStrokeJoin.Round;
            c.DrawPath(z, rim);
            using var shine = Stroke(SKColor.Parse("#BFD6FF").WithAlpha(150), 5);
            shine.StrokeJoin = SKStrokeJoin.Round;
            c.Save();
            c.ClipPath(z);
            c.Translate(0, 9);
            c.DrawPath(z, shine);
            c.Restore();
        }, dy: 14, blur: 12, colour: SKColor.Parse("#7A4A00").WithAlpha(90));
        c.Restore();
    }

    /// <summary>
    /// The Zuggsoft "Z" (zMUD's and cMUD's), as Zugg asked for it in Classic Refined: the top bar starts with a serif that
    /// hooks down at its left end, and the bottom bar ends in a tail that sweeps up at its right. Bars 112 units thick,
    /// the diagonal as thick (perpendicular) as a bar; drawn upright, Classic Refined slants it.
    /// </summary>
    private static SKPath ZuggsoftZ()
    {
        const float left = 250, right = 790, top = 226, bottom = 804, bar = 112;
        var height = bottom - top - 2 * bar;
        var width = right - left;
        var shift = bar * MathF.Sqrt(width * width + height * height) / height; // the diagonal's horizontal thickness
        var path = new SKPath();
        // The serif: a point below the top bar's left end, rising into the bar's top edge.
        path.MoveTo(left - 34, top + bar + 84);
        path.CubicTo(left - 36, top + 70, left - 16, top + 6, left + 40, top);
        path.LineTo(right + 14, top);                         // the top edge
        path.LineTo(right - 6, top + bar);                    // the top bar's right end, cut at a slant
        path.LineTo(left + shift, bottom - bar);              // down the diagonal's right side
        path.LineTo(right - 70, bottom - bar);                // the bottom bar's top edge, towards the tail
        // The tail: the bottom bar sweeps up to a point beyond its right end, then back along its underside.
        path.CubicTo(right - 6, bottom - bar, right + 40, bottom - bar - 40, right + 74, bottom - bar - 150);
        path.CubicTo(right + 70, bottom - 40, right + 14, bottom, right - 80, bottom);
        path.LineTo(left - 14, bottom);                       // the bottom edge
        path.LineTo(left + 8, bottom - bar);                  // the bottom bar's left end, cut at a slant
        path.LineTo(right - shift, top + bar);                // up the diagonal's left side
        path.LineTo(left + 54, top + bar);                    // the top bar's bottom edge, back to the serif
        path.CubicTo(left + 10, top + bar, left - 18, top + bar + 30, left - 34, top + bar + 84);
        path.Close();
        return path;
    }

    /// <summary>A Z in the box (left, top, right, bottom) with horizontal bars <paramref name="bar"/> thick.</summary>
    private static SKPath ZPath(float left, float top, float right, float bottom, float bar)
    {
        // The diagonal runs from the top bar's bottom-right to the bottom bar's top-left, as thick as a bar.
        var height = bottom - top - 2 * bar;
        var width = right - left;
        var length = MathF.Sqrt(width * width + height * height);
        var shift = bar * length / height; // the diagonal's horizontal thickness for a perpendicular thickness of `bar`
        var path = new SKPath();
        path.MoveTo(left, top);
        path.LineTo(right, top);
        path.LineTo(right, top + bar);
        path.LineTo(left + shift, bottom - bar);
        path.LineTo(right, bottom - bar);
        path.LineTo(right, bottom);
        path.LineTo(left, bottom);
        path.LineTo(left, bottom - bar);
        path.LineTo(right - shift, top + bar);
        path.LineTo(left, top + bar);
        path.Close();
        return path;
    }

    /// <summary>A crescent from <paramref name="a"/> to <paramref name="b"/>: out along one cubic, back along another.</summary>
    private static void Crescent(SKCanvas c, (float X, float Y) a, (float X, float Y) b,
        ((float X, float Y) C1, (float X, float Y) C2) outward, ((float X, float Y) C1, (float X, float Y) C2) back, SKShader shader)
    {
        using var path = new SKPath();
        path.MoveTo(a.X, a.Y);
        path.CubicTo(outward.C1.X, outward.C1.Y, outward.C2.X, outward.C2.Y, b.X, b.Y);
        path.CubicTo(back.C1.X, back.C1.Y, back.C2.X, back.C2.Y, a.X, a.Y);
        path.Close();
        using var paint = new SKPaint { IsAntialias = true, Shader = shader };
        c.DrawPath(path, paint);
    }

    private static SKShader Gold() => SKShader.CreateLinearGradient(new SKPoint(300, 250), new SKPoint(880, 520),
        [SKColor.Parse("#FFE07A"), SKColor.Parse("#F5A300")], SKShaderTileMode.Clamp);

    private static SKShader BlueSweep() => SKShader.CreateLinearGradient(new SKPoint(160, 700), new SKPoint(820, 640),
        [SKColor.Parse("#1D4FE8"), SKColor.Parse("#3C8DFF")], SKShaderTileMode.Clamp);

    /// <summary>
    /// Text in runs of colour, centred on <paramref name="centre"/> at <paramref name="baseline"/>; with an outline, each
    /// run's outline is drawn under all of the fills.
    /// </summary>
    private static void Wordmark(SKCanvas c, SKTypeface face, float size, float centre, float baseline,
        (string Text, SKColor Colour) first, (string Text, SKColor Colour) second, float tracking = 0,
        (SKColor Colour, float Width)? outline = null)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        var w1 = font.MeasureText(first.Text);
        var w2 = font.MeasureText(second.Text);
        var left = centre - (w1 + tracking + w2) / 2;
        var x2 = left + w1 + tracking;
        if (outline is { } o)
        {
            using var stroke = Stroke(o.Colour, o.Width);
            stroke.StrokeJoin = SKStrokeJoin.Round;
            c.DrawText(first.Text, left, baseline, SKTextAlign.Left, font, stroke);
            c.DrawText(second.Text, x2, baseline, SKTextAlign.Left, font, stroke);
        }
        using (var p1 = Fill(first.Colour)) c.DrawText(first.Text, left, baseline, SKTextAlign.Left, font, p1);
        using (var p2 = Fill(second.Colour)) c.DrawText(second.Text, x2, baseline, SKTextAlign.Left, font, p2);
    }

    /// <summary>Draws with a forward slant (an oblique of about 11°) pivoting on a point of the baseline.</summary>
    private static void Slanted(SKCanvas c, float x, float baseline, Action draw)
    {
        c.Save();
        c.Translate(x, baseline);
        c.Skew(-0.2f, 0);
        c.Translate(-x, -baseline);
        draw();
        c.Restore();
    }

    /// <summary>Draws into a layer that casts a soft shadow below it.</summary>
    private static void Shadowed(SKCanvas c, Action draw, float dy = 6, float blur = 8, SKColor? colour = null)
    {
        using var layer = new SKPaint
        {
            ImageFilter = SKImageFilter.CreateDropShadow(0, dy, blur / 2, blur / 2, colour ?? SKColor.Parse("#000814").WithAlpha(140)),
        };
        c.SaveLayer(layer);
        draw();
        c.Restore();
    }

    // ------------------------------------------------------------------ grounds

    /// <summary>The icon's tile: a shadow under the superellipse, then the ground clipped to it. Leaves the clip in place.</summary>
    private static void Tile(SKCanvas c, Action<SKCanvas> ground)
    {
        using var shape = Squircle(0);
        using (var shadow = new SKPaint
               {
                   IsAntialias = true,
                   Color = SKColors.Black.WithAlpha(80),
                   MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14),
               })
        {
            c.Save();
            c.Translate(0, 12);
            c.DrawPath(shape, shadow);
            c.Restore();
        }
        c.ClipPath(shape, antialias: true);
        ground(c);
    }

    private static void SoftGround(SKCanvas c)
    {
        using var bg = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 100), new SKPoint(0, 924), [SoftTop, SoftBottom], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, 1024, 1024, bg);
        Glow(c, new SKPoint(300, 230), 520, Teal.WithAlpha(77));
        Rim(c, SKColors.White.WithAlpha(26), 12);
    }

    private static void MidnightGround(SKCanvas c)
    {
        using var bg = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 100), new SKPoint(0, 924),
                [SKColor.Parse("#0B3D82"), SKColor.Parse("#07204F"), SKColor.Parse("#030B21")], [0, 0.45f, 1], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, 1024, 1024, bg);
        Glow(c, new SKPoint(330, 150), 620, SKColor.Parse("#2F7BE6").WithAlpha(77));
        using var rim = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 16,
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 100), new SKPoint(0, 924),
                [SKColor.Parse("#3A8BFF"), SKColor.Parse("#1C55C4"), SKColor.Parse("#0E2F7A")], [0, 0.55f, 1], SKShaderTileMode.Clamp),
        };
        using var shape = Squircle(0);
        c.DrawPath(shape, rim);
    }

    private static void GoldGround(SKCanvas c)
    {
        using var bg = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 100), new SKPoint(0, 924),
                [SKColor.Parse("#FFDC5C"), SKColor.Parse("#FFC21F"), SKColor.Parse("#F29D00")], [0, 0.5f, 1], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, 1024, 1024, bg);
        Glow(c, new SKPoint(360, 170), 640, SKColors.White.WithAlpha(90));
        Rim(c, SKColor.Parse("#FFF0B0").WithAlpha(220), 26);
    }

    private static void Glow(SKCanvas c, SKPoint centre, float radius, SKColor colour)
    {
        using var paint = new SKPaint
        {
            Shader = SKShader.CreateRadialGradient(centre, radius, [colour, colour.WithAlpha(0)], SKShaderTileMode.Clamp),
        };
        c.DrawRect(0, 0, 1024, 1024, paint);
    }

    /// <summary>A thin light edge just inside the tile (the stroke is centred on the clipped edge, so half shows).</summary>
    private static void Rim(SKCanvas c, SKColor colour, float width)
    {
        using var shape = Squircle(0);
        using var paint = Stroke(colour, width, SKStrokeCap.Butt);
        c.DrawPath(shape, paint);
    }

    /// <summary>Apple's icon shape: a superellipse |x|^5 + |y|^5 = 412^5 around the canvas centre, grown by <paramref name="grow"/>.</summary>
    public static SKPath Squircle(float grow)
    {
        const float n = 5, centre = 512;
        var half = 412 + grow;
        var path = new SKPath();
        for (var i = 0; i < 720; i++)
        {
            var t = i * MathF.PI * 2 / 720;
            var (cos, sin) = (MathF.Cos(t), MathF.Sin(t));
            var x = centre + half * MathF.Sign(cos) * MathF.Pow(MathF.Abs(cos), 2 / n);
            var y = centre + half * MathF.Sign(sin) * MathF.Pow(MathF.Abs(sin), 2 / n);
            if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
        }
        path.Close();
        return path;
    }

    // ------------------------------------------------------------------ paint helpers

    private static SKPaint Fill(SKColor colour) => new() { IsAntialias = true, Color = colour };

    private static SKPaint Stroke(SKColor colour, float width, SKStrokeCap cap = SKStrokeCap.Round) => new()
    {
        IsAntialias = true,
        Color = colour,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = width,
        StrokeCap = cap,
        StrokeJoin = SKStrokeJoin.Round,
    };

    private static SKPath Polyline(params (float X, float Y)[] points)
    {
        var path = new SKPath();
        path.MoveTo(points[0].X, points[0].Y);
        foreach (var (x, y) in points.Skip(1)) path.LineTo(x, y);
        return path;
    }
}

/// <summary>
/// One icon choice. <see cref="Small"/> (when there is one) replaces <see cref="Large"/> under <see cref="SmallBelow"/> px.
/// </summary>
internal sealed record IconDesign(string Id, string Name, string Description, Action<SKCanvas> Large, Action<SKCanvas>? Small)
{
    public const int SmallBelow = 64;

    public Action<SKCanvas> For(int px) => px < SmallBelow && Small is not null ? Small : Large;
}
