using UnityEngine;

public abstract class BaseDropPoint : MonoBehaviour, IInteractable
{
    [Header("Base Point Settings")]
    public Transform placementSlot;

    [Header("Hologram Settings")]
    public Material hologramMaterial;    // สีเขียว (วางได้)
    public Material redHologramMaterial; // สีแดง (วางไม่ได้) - ลาก Material สีแดงโปร่งใสมาใส่ที่นี่

    [HideInInspector] public GameObject currentPlacedItem = null;
    [HideInInspector] public GameObject hologramInstance = null;

    public static readonly System.Collections.Generic.List<BaseDropPoint> allDropPoints = new System.Collections.Generic.List<BaseDropPoint>();

    protected virtual void OnEnable()
    {
        if (!allDropPoints.Contains(this))
        {
            allDropPoints.Add(this);
        }
    }

    protected virtual void OnDisable()
    {
        allDropPoints.Remove(this);
    }

    public static BaseDropPoint GetDropPointHolding(GameObject item)
    {
        if (item == null) return null;
        for (int i = 0; i < allDropPoints.Count; i++)
        {
            if (allDropPoints[i] != null && allDropPoints[i].currentPlacedItem == item)
            {
                return allDropPoints[i];
            }
        }

        // Fallback ในกรณีที่ไม่ได้ลงทะเบียน
        BaseDropPoint[] dropPoints = Object.FindObjectsByType<BaseDropPoint>(FindObjectsSortMode.None);
        for (int i = 0; i < dropPoints.Length; i++)
        {
            if (dropPoints[i] != null && dropPoints[i].currentPlacedItem == item)
            {
                return dropPoints[i];
            }
        }

        return null;
    }

    protected virtual void Update()
    {
        // หากกำลังแสดง Hologram อยู่ ให้เช็คตลอดว่าสามารถวางได้ไหม เพื่ออัปเดตสี
        if (hologramInstance != null)
        {
            UpdateHologramColor(CanPlaceHere());
        }
    }

    // ฟังก์ชันให้คลาสลูกเขียนเงื่อนไขเช็คว่าตอนนี้วางได้หรือเปล่า (True = วางได้, False = วางไม่ได้)
    public virtual bool CanPlaceHere()
    {
        return true; // ค่าเริ่มต้นของ Base คือวางได้
    }

    // ฟังก์ชันอัปเดตเปลี่ยน Material ของโฮโลแกรม
    public void UpdateHologramColor(bool isAvailable)
    {
        if (hologramInstance == null) return;

        Material targetMat = isAvailable ? hologramMaterial : redHologramMaterial;
        if (targetMat == null) return;

        Renderer[] renderers = hologramInstance.GetComponentsInChildren<Renderer>();
        foreach (Renderer rend in renderers)
        {
            Material[] mats = new Material[rend.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = targetMat;
            }
            rend.materials = mats;
        }
    }

    // --- Implement จาก IInteractable ---
    public virtual string GetInteractPrompt()
    {
        if (currentPlacedItem != null)
        {
            PackageBox box = currentPlacedItem.GetComponent<PackageBox>();
            string itemName = box != null ? "Box" : "Item";
            return $"[Q] or [E] Pick Up {itemName}";
        }
        return string.Empty;
    }

    public virtual void Interact(PlayerInteractor interactor)
    {
        if (currentPlacedItem != null)
        {
            PlayerPickupSystem pickupSystem = interactor.GetComponent<PlayerPickupSystem>();
            if (pickupSystem != null)
            {
                pickupSystem.PickUpItemFromDropPoint(this);
            }
        }
    }
    // ------------------------------------

    public virtual void ShowHologram(GameObject heldPrefab)
    {
        Transform targetSlot = placementSlot != null ? placementSlot : transform;

        if (hologramInstance == null && heldPrefab != null)
        {
            hologramInstance = Instantiate(heldPrefab, targetSlot.position, targetSlot.rotation);
            hologramInstance.transform.localScale = targetSlot.localScale;

            Destroy(hologramInstance.GetComponent<Rigidbody>());
            Destroy(hologramInstance.GetComponent<Collider>());
            Destroy(hologramInstance.GetComponent<ItemObject>());

            // MimicPackage มี [RequireComponent(typeof(PackageBox))]
            // ถ้าลบ PackageBox ออกจาก hologram ของ mimic จะขึ้น error
            // "Can't remove PackageBox because MimicPackage depends on it"
            // เก็บทั้งสองคอมโพเนนต์ไว้แต่ปิดการทำงาน (hologram ไม่มี collider อยู่แล้ว)
            MimicPackage mimic = hologramInstance.GetComponent<MimicPackage>();
            if (mimic != null)
            {
                mimic.enabled = false;
                PackageBox mimicBox = hologramInstance.GetComponent<PackageBox>();
                if (mimicBox != null) mimicBox.enabled = false;
            }
            else
            {
                Destroy(hologramInstance.GetComponent<PackageBox>());
            }

            // เช็คสถานะตอนสร้างครั้งแรกแล้วใส่สีให้ถูกต้องทันที
            bool canPlace = CanPlaceHere();
            Material initialMat = canPlace ? hologramMaterial : redHologramMaterial;

            if (initialMat != null)
            {
                Renderer[] renderers = hologramInstance.GetComponentsInChildren<Renderer>();
                foreach (Renderer rend in renderers)
                {
                    Material[] mats = new Material[rend.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++)
                    {
                        mats[i] = initialMat;
                    }
                    rend.materials = mats;
                }
            }
        }
    }

    public virtual void HideHologram()
    {
        if (hologramInstance != null)
        {
            Destroy(hologramInstance);
        }
    }

    public virtual void PlaceItem(GameObject itemToPlace, float itemWeight)
    {
        HideHologram();
        currentPlacedItem = itemToPlace;

        if (placementSlot != null)
        {
            currentPlacedItem.transform.SetParent(placementSlot);
            currentPlacedItem.transform.localPosition = Vector3.zero;
            currentPlacedItem.transform.localRotation = Quaternion.identity;
        }
        else
        {
            currentPlacedItem.transform.position = transform.position;
            currentPlacedItem.transform.rotation = transform.rotation;
        }

        Rigidbody rb = currentPlacedItem.GetComponent<Rigidbody>();
        if (rb != null) { rb.isKinematic = true; }

        Collider col = currentPlacedItem.GetComponent<Collider>();
        if (col != null) { col.enabled = true; }
    }

    public virtual GameObject RemoveItem()
    {
        if (currentPlacedItem == null) return null;

        GameObject itemToTake = currentPlacedItem;
        currentPlacedItem = null;

        Collider col = itemToTake.GetComponent<Collider>();
        if (col != null) { col.enabled = true; }

        return itemToTake;
    }
}