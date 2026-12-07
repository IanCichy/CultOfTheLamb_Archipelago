using UnityEngine;

namespace Archipelago.CultOfTheLamb.UI;

// Owns one panel's OnGUI callback so it can be turned off. Having an OnGUI method at all makes
// Unity call it several times a frame, even when it returns straight away, and a disabled component
// gets no calls. One per panel, so each panel can be turned off on its own.
internal class ApPanelHost : MonoBehaviour
{
    internal ApPanelBase Panel;

    private void OnGUI()
    {
        Panel?.Draw();
    }
}
