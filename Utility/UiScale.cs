using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace SimpleTweaksPlugin;

/// <summary>出廠字級（16 px）下的設計像素換成目前字級的像素。</summary>
/// <remarks>GetFontSize() 已含全域縮放，不再乘 GlobalScale；只能在畫面繪製中、沒推其他字型時呼叫。</remarks>
public static class UiScale {
    // Dalamud 出廠字級（internal InterfaceManager.DefaultFontSizePx）；UiBuilder.DefaultFontSizePx 是使用者改過的字級，當分母會抵銷放大。
    private const float FactoryFontSizePx = 16f;

    public static float Px(float designPixels) => designPixels * ImGui.GetFontSize() / FactoryFontSizePx;

    public static Vector2 Px(float x, float y) => new(Px(x), Px(y));

    public static Vector2 Px(Vector2 design) => design * (ImGui.GetFontSize() / FactoryFontSizePx);

    /// <summary>給 Dalamud Window 的 Size／SizeConstraints：Window 套用時會再乘 GlobalScale，這裡先除掉。要在 PreDraw 呼叫。</summary>
    public static Vector2 WindowSize(float x, float y) => new Vector2(x, y) * (ImGui.GetFontSize() / (FactoryFontSizePx * ImGuiHelpers.GlobalScale));
}
