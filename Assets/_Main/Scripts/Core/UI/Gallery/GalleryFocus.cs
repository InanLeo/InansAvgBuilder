using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Keep uGUI's submit and pointer dispatch. Movement and cancel stay inside the active gallery.
internal sealed class GalleryFocus : MonoBehaviour, IMoveHandler, ICancelHandler, ICanvasRaycastFilter
{
    internal GalleryMenu owner;
    internal bool diamond;

    public void OnMove(AxisEventData data)
    {
        owner.Move(data.moveDir);
        data.Use();
    }

    public void OnCancel(BaseEventData data)
    {
        owner.Back();
        data.Use();
    }

    public bool IsRaycastLocationValid(Vector2 point, Camera camera)
    {
        if (!diamond) return true;
        var rect = (RectTransform)transform;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, point, camera, out var local) &&
            Mathf.Abs(local.x) + Mathf.Abs(local.y) <= rect.rect.width * 0.5f;
    }
}
