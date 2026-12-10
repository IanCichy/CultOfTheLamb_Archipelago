using UnityEngine;

namespace Archipelago.CultOfTheLamb.UI;

// Calls one panel's Draw from OnGUI. One host per panel.
// Disabled while its panel is closed. Unity calls any OnGUI several times a frame.
internal class ApPanelHost : MonoBehaviour
{
    internal ApPanelBase Panel;

    private void OnGUI()
    {
        Panel?.Draw();
    }
}
