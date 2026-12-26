namespace Gladius.Core.Models;

public sealed record LayoutCardFrame(
    int Index,
    float CenterX,
    float CenterY,
    float Width,
    float Height,
    float Scale,
    float RotationDegrees,
    float ShearX,
    float Opacity,
    int ZOrder,
    bool IsSelected);

public sealed record LayoutViewportResult(
    GalleryLayout EffectiveLayout,
    IReadOnlyList<LayoutCardFrame> Cards,
    float TotalContentWidth,
    float TotalContentHeight,
    float MaxScrollX,
    float MaxScrollY,
    float CenterOffsetX,
    int GridColumns);
