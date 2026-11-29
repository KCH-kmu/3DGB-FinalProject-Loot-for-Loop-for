using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public sealed class InventoryGridSlot : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IDropHandler, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    InventoryView view;
    public InventoryArea Area { get; private set; }
    public bool IsBag => Area == InventoryArea.Bag;
    public bool Available { get; set; }
    public int SlotIndex { get; set; }
    public void Initialize(InventoryView owner, InventoryArea area, int slot) { view = owner; Area = area; SlotIndex = slot; }
    public void OnBeginDrag(PointerEventData e) { if (Available && e.button == PointerEventData.InputButton.Left) view.BeginDrag(Area, SlotIndex, e); }
    public void OnDrag(PointerEventData e) => view.Drag(e);
    public void OnEndDrag(PointerEventData e) => view.CancelDrag();
    public void OnDrop(PointerEventData e) { if (Available) view.Drop(Area, SlotIndex); }
    public void OnPointerEnter(PointerEventData e) => view.Hover(this, true);
    public void OnPointerExit(PointerEventData e) => view.Hover(this, false);
    public void OnPointerClick(PointerEventData e)
    {
        if (!Available) return;
        if (e.button == PointerEventData.InputButton.Right) view.Split(Area, SlotIndex);
        else if (e.button == PointerEventData.InputButton.Left &&
            (e.clickCount == 2 || (Keyboard.current != null && Keyboard.current.shiftKey.isPressed))) view.Quick(Area, SlotIndex);
    }
}
