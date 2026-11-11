using Avalonia.Input;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Pointer event of a <see cref="PixelCanvas"/> in image pixel coordinates. <see cref="X"/> and <see cref="Y"/>
/// are the pixel under the pointer (floored, may lie outside the image: check <see cref="IsInImage"/>).
/// A struct, so raising canvas events never allocates.
/// </summary>
public readonly record struct PixelPointerEventArgs(int X, int Y, bool IsInImage, KeyModifiers Modifiers);
