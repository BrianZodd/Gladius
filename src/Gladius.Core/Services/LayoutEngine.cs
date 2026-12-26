using Gladius.Core.Models;

namespace Gladius.Core.Services;

public sealed class LayoutEngine
{
    public const float StripSpacing = 12f;
    public const float StripShearX = -0.18f;

    private static readonly GalleryLayout[] ConcreteLayouts =
    [
        GalleryLayout.ShearedStrip,
        GalleryLayout.Carousel,
        GalleryLayout.Depth,
        GalleryLayout.Fan,
        GalleryLayout.Grid
    ];

    private readonly Random _rng;
    private readonly HashSet<GalleryLayout> _usedRandomLayouts = [];

    public LayoutEngine(Random? rng = null)
    {
        _rng = rng ?? Random.Shared;
    }

    public GalleryLayout ResolveLayout(GladiusConfig cfg)
    {
        if (cfg.GalleryLayout != GalleryLayout.Random)
            return cfg.GalleryLayout;

        List<GalleryLayout> candidates = ConcreteLayouts
            .Where(l => !(cfg.ExcludeGridFromRandom && l == GalleryLayout.Grid))
            .ToList();

        if (cfg.DontRepeatLayouts)
        {
            List<GalleryLayout> unseen = candidates.Where(l => !_usedRandomLayouts.Contains(l)).ToList();
            if (unseen.Count == 0)
            {
                _usedRandomLayouts.Clear();
                unseen = candidates;
            }
            GalleryLayout chosen = unseen[_rng.Next(unseen.Count)];
            _usedRandomLayouts.Add(chosen);
            return chosen;
        }

        return candidates[_rng.Next(candidates.Count)];
    }

    public static GalleryLayout CycleLayout(GalleryLayout current, int delta)
    {
        int idx = Array.IndexOf(ConcreteLayouts, current);
        if (idx < 0) idx = 0;
        int next = (idx + delta) % ConcreteLayouts.Length;
        if (next < 0) next += ConcreteLayouts.Length;
        return ConcreteLayouts[next];
    }

    public static LayoutViewportResult Compute(
        GalleryLayout layout,
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        float scrollX,
        float scrollY,
        GladiusConfig cfg)
    {
        if (itemCount <= 0 || viewportWidth <= 1f || viewportHeight <= 1f)
            return new LayoutViewportResult(layout, [], 0f, 0f, 0f, 0f, 0f, 1);

        selectedIndex = Math.Clamp(selectedIndex, 0, itemCount - 1);

        return layout switch
        {
            GalleryLayout.ShearedStrip => ComputeShearedStrip(itemCount, selectedIndex, viewportWidth, viewportHeight, scrollX, cfg),
            GalleryLayout.Carousel => ComputeCarousel(itemCount, selectedIndex, viewportWidth, viewportHeight, cfg),
            GalleryLayout.Depth => ComputeDepth(itemCount, selectedIndex, viewportWidth, viewportHeight, cfg),
            GalleryLayout.Fan => ComputeFan(itemCount, selectedIndex, viewportWidth, viewportHeight, cfg),
            GalleryLayout.Grid => ComputeGrid(itemCount, selectedIndex, viewportWidth, viewportHeight, scrollY, cfg),
            _ => ComputeShearedStrip(itemCount, selectedIndex, viewportWidth, viewportHeight, scrollX, cfg)
        };
    }

    public static float ComputeTargetScrollX(
        GalleryLayout layout,
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        GladiusConfig cfg)
    {
        if (layout != GalleryLayout.ShearedStrip || itemCount <= 0 || viewportWidth <= 1f)
            return 0f;

        float tileW = ComputeStripTileWidth(viewportWidth, cfg.NumberOfPictures);
        float step = tileW + StripSpacing;
        float totalW = itemCount * step - StripSpacing;
        if (totalW <= viewportWidth)
            return 0f; // Centered; no horizontal scroll needed.

        // Center the selected tile in the viewport, clamped to valid scroll bounds.
        float selectedCenter = selectedIndex * step + tileW * 0.5f;
        float desired = selectedCenter - viewportWidth * 0.5f;
        return Math.Clamp(desired, 0f, Math.Max(0f, totalW - viewportWidth));
    }

    private static float ComputeStripTileWidth(float viewportWidth, int visibleCount)
    {
        int count = Math.Clamp(visibleCount, 3, 15);
        return Math.Max(40f, (viewportWidth - StripSpacing * (count + 1)) / count);
    }

    private static LayoutViewportResult ComputeShearedStrip(
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        float scrollX,
        GladiusConfig cfg)
    {
        float tileW = ComputeStripTileWidth(viewportWidth, cfg.NumberOfPictures);
        float tileH = viewportHeight * 0.54f;
        float centerY = viewportHeight * 0.48f;
        float step = tileW + StripSpacing;
        float totalW = itemCount * step - StripSpacing;

        // Always center the strip horizontally when fewer wallpapers fit inside the viewport.
        float centerOffsetX = totalW < viewportWidth ? (viewportWidth - totalW) * 0.5f : 0f;
        float maxScrollX = Math.Max(0f, totalW - viewportWidth);
        float clampedScrollX = Math.Clamp(scrollX, 0f, maxScrollX);

        float shear = cfg.Shear && !cfg.FlatGalleryCards ? StripShearX : 0f;
        List<LayoutCardFrame> cards = [];

        int first = centerOffsetX > 0f ? 0 : Math.Max(0, (int)(clampedScrollX / step) - 1);
        int last = centerOffsetX > 0f ? itemCount - 1 : Math.Min(itemCount - 1, (int)((clampedScrollX + viewportWidth) / step) + 1);

        for (int i = first; i <= last; i++)
        {
            float left = centerOffsetX + i * step - clampedScrollX;
            bool isSelected = i == selectedIndex;
            float scale = isSelected ? 1.04f : 1.0f;
            cards.Add(new LayoutCardFrame(
                Index: i,
                CenterX: left + tileW * 0.5f,
                CenterY: centerY,
                Width: tileW,
                Height: tileH,
                Scale: scale,
                RotationDegrees: 0f,
                ShearX: shear,
                Opacity: 1f,
                ZOrder: isSelected ? 10 : 1,
                IsSelected: isSelected));
        }

        return new LayoutViewportResult(GalleryLayout.ShearedStrip, cards, totalW, tileH, maxScrollX, 0f, centerOffsetX, itemCount);
    }

    private static LayoutViewportResult ComputeCarousel(
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        GladiusConfig cfg)
    {
        float heroW = Math.Min(viewportWidth * 0.42f, viewportHeight * 0.82f);
        float heroH = heroW * 9f / 16f;
        float centerX = viewportWidth * 0.5f;
        float centerY = viewportHeight * 0.48f;
        int maxRadius = cfg.LimitVisibleCards ? 3 : 6;

        List<LayoutCardFrame> cards = [];
        int start = Math.Max(0, selectedIndex - maxRadius);
        int end = Math.Min(itemCount - 1, selectedIndex + maxRadius);

        for (int i = start; i <= end; i++)
        {
            int d = i - selectedIndex;
            int absD = Math.Abs(d);
            float scale = absD == 0 ? 1.0f : MathF.Max(0.58f, 1.0f - absD * 0.14f);
            float offsetX = d * (heroW * 0.56f);
            float opacity = absD == 0 ? 1.0f : MathF.Max(0.35f, 1.0f - absD * 0.22f);
            float rotation = cfg.FlatGalleryCards ? 0f : -d * 3.5f;

            cards.Add(new LayoutCardFrame(
                Index: i,
                CenterX: centerX + offsetX,
                CenterY: centerY,
                Width: heroW,
                Height: heroH,
                Scale: scale,
                RotationDegrees: rotation,
                ShearX: 0f,
                Opacity: opacity,
                ZOrder: 100 - absD,
                IsSelected: d == 0));
        }

        cards.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        return new LayoutViewportResult(GalleryLayout.Carousel, cards, viewportWidth, heroH, 0f, 0f, 0f, itemCount);
    }

    private static LayoutViewportResult ComputeDepth(
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        GladiusConfig cfg)
    {
        float heroW = Math.Min(viewportWidth * 0.44f, viewportHeight * 0.85f);
        float heroH = heroW * 9f / 16f;
        float centerX = viewportWidth * 0.5f;
        float centerY = viewportHeight * 0.48f;
        int maxRadius = cfg.LimitVisibleCards ? 4 : 7;

        List<LayoutCardFrame> cards = [];
        int start = Math.Max(0, selectedIndex - maxRadius);
        int end = Math.Min(itemCount - 1, selectedIndex + maxRadius);

        for (int i = start; i <= end; i++)
        {
            int d = i - selectedIndex;
            int absD = Math.Abs(d);
            float scale = MathF.Pow(0.84f, absD);
            float offsetX = d * (heroW * 0.34f) * MathF.Pow(0.92f, absD);
            float offsetY = absD * 14f;
            float opacity = absD == 0 ? 1.0f : MathF.Max(0.22f, 1.0f - absD * 0.20f);

            cards.Add(new LayoutCardFrame(
                Index: i,
                CenterX: centerX + offsetX,
                CenterY: centerY + offsetY,
                Width: heroW,
                Height: heroH,
                Scale: scale,
                RotationDegrees: 0f,
                ShearX: 0f,
                Opacity: opacity,
                ZOrder: 100 - absD,
                IsSelected: d == 0));
        }

        cards.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        return new LayoutViewportResult(GalleryLayout.Depth, cards, viewportWidth, heroH, 0f, 0f, 0f, itemCount);
    }

    private static LayoutViewportResult ComputeFan(
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        GladiusConfig cfg)
    {
        float heroW = Math.Min(viewportWidth * 0.34f, viewportHeight * 0.68f);
        float heroH = heroW * 9f / 16f;
        float centerX = viewportWidth * 0.5f;
        float centerY = viewportHeight * 0.50f;
        int maxRadius = (cfg.LimitVisibleCards && !cfg.ExcludeFanFromCardLimit) ? 3 : 6;

        List<LayoutCardFrame> cards = [];
        int start = Math.Max(0, selectedIndex - maxRadius);
        int end = Math.Min(itemCount - 1, selectedIndex + maxRadius);

        for (int i = start; i <= end; i++)
        {
            int d = i - selectedIndex;
            int absD = Math.Abs(d);
            float angleDeg = cfg.FlatGalleryCards ? 0f : d * 9.5f;
            float scale = absD == 0 ? 1.05f : MathF.Max(0.65f, 1.0f - absD * 0.08f);
            float offsetX = d * (heroW * 0.44f);
            float arcDropY = cfg.FlatGalleryCards ? 0f : (d * d) * 16f;
            float opacity = absD == 0 ? 1.0f : MathF.Max(0.35f, 1.0f - absD * 0.14f);

            cards.Add(new LayoutCardFrame(
                Index: i,
                CenterX: centerX + offsetX,
                CenterY: centerY + arcDropY,
                Width: heroW,
                Height: heroH,
                Scale: scale,
                RotationDegrees: angleDeg,
                ShearX: 0f,
                Opacity: opacity,
                ZOrder: 100 - absD,
                IsSelected: d == 0));
        }

        cards.Sort((a, b) => a.ZOrder.CompareTo(b.ZOrder));
        return new LayoutViewportResult(GalleryLayout.Fan, cards, viewportWidth, heroH, 0f, 0f, 0f, itemCount);
    }

    private static LayoutViewportResult ComputeGrid(
        int itemCount,
        int selectedIndex,
        float viewportWidth,
        float viewportHeight,
        float scrollY,
        GladiusConfig cfg)
    {
        float marginX = Math.Max(48f, viewportWidth * 0.06f);
        float topPad = 72f;
        float bottomPad = 110f;
        float gap = 18f;
        float availW = Math.Max(200f, viewportWidth - marginX * 2f);

        int cols = Math.Clamp((int)(availW / 280f), 2, 6);
        int effectiveCols = Math.Min(cols, itemCount);
        float cardW = (availW - gap * (cols - 1)) / cols;
        float cardH = cardW * 9f / 16f;

        // Center the grid horizontally when total items fit in fewer columns than max columns.
        float usedRowW = effectiveCols * cardW + Math.Max(0, effectiveCols - 1) * gap;
        float startX = (viewportWidth - usedRowW) * 0.5f;

        int totalRows = (itemCount + cols - 1) / cols;
        float totalH = topPad + totalRows * cardH + Math.Max(0, totalRows - 1) * gap + bottomPad;
        float maxScrollY = Math.Max(0f, totalH - viewportHeight);
        float clampedScrollY = Math.Clamp(scrollY, 0f, maxScrollY);

        // Vertically center the grid when all rows fit on screen.
        float verticalCenterOffset = totalH < viewportHeight ? (viewportHeight - totalH) * 0.5f : 0f;

        float rowStep = cardH + gap;
        int firstRow = Math.Max(0, (int)((clampedScrollY - topPad) / rowStep) - 1);
        int lastRow = Math.Min(totalRows - 1, (int)((clampedScrollY + viewportHeight - topPad) / rowStep) + 1);

        List<LayoutCardFrame> cards = [];
        for (int row = firstRow; row <= lastRow; row++)
        {
            int rowStart = row * cols;
            int rowCount = Math.Min(cols, itemCount - rowStart);
            float rowW = rowCount * cardW + Math.Max(0, rowCount - 1) * gap;
            float rowLeft = totalRows == 1 ? startX : (viewportWidth - rowW) * 0.5f;

            for (int c = 0; c < rowCount; c++)
            {
                int i = rowStart + c;
                bool isSelected = i == selectedIndex;
                float cx = rowLeft + c * (cardW + gap) + cardW * 0.5f;
                float cy = verticalCenterOffset + topPad + row * rowStep + cardH * 0.5f - clampedScrollY;

                cards.Add(new LayoutCardFrame(
                    Index: i,
                    CenterX: cx,
                    CenterY: cy,
                    Width: cardW,
                    Height: cardH,
                    Scale: isSelected ? 1.04f : 1.0f,
                    RotationDegrees: 0f,
                    ShearX: 0f,
                    Opacity: 1f,
                    ZOrder: isSelected ? 10 : 1,
                    IsSelected: isSelected));
            }
        }

        return new LayoutViewportResult(GalleryLayout.Grid, cards, usedRowW, totalH, 0f, maxScrollY, startX, cols);
    }
}
