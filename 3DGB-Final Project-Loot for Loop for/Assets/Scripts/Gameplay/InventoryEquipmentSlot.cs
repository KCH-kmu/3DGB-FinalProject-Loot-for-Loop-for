using UnityEngine;
using UnityEngine.EventSystems;

public sealed class InventoryEquipmentSlot : MonoBehaviour, IDropHandler
{
    InventoryView view;
    InventoryEquipment equipment;
    public void Initialize(InventoryView view, InventoryEquipment equipment)
    {
        this.view = view; this.equipment = equipment;
    }
    public void OnDrop(PointerEventData eventData) => view.DropEquipment(equipment);
}
