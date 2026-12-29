using UnityEngine;
using UnityEngine.EventSystems;

// Sample once at the final slider value, including tap-to-position.
public sealed class EffectsPreview : MonoBehaviour, IPointerUpHandler
{
    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            SfxManager.Cue(Fx.Equip, .52f);
    }
}
