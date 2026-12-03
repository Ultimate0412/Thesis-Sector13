using System.Collections;
using UnityEngine;

/// <summary>
/// ลูกศรนำทางสำหรับ Day 1 (แสดงครั้งเดียวต่อช่องเซฟ)
/// ลำดับการสอน:
/// 1. ชี้ไปที่ชั้นวางของ (ItemSpawner) ให้ผู้เล่นกด E เติมกล่อง
/// 2. เมื่อหยิบ PackageBox ครั้งแรก → ชี้ไปที่จุดส่งของที่เปิดใช้งานอยู่
/// 3. เมื่อส่งของสำเร็จครั้งแรก → ซ่อนลูกศร
/// 4. เมื่อส่งครบโควต้าของวัน → ชี้ไปที่จุดจบวัน
/// 5. จบ Day 1 → บันทึกว่า tutorial ของช่องนี้เสร็จแล้ว
/// </summary>
public class TutorialGuideController : MonoBehaviour
{
    public const string TutorialDoneKeyPrefix = "Sector13.Tutorial.Day1Done.";

    public static string TutorialDoneKey(int slot)
    {
        return TutorialDoneKeyPrefix + Mathf.Clamp(slot, 1, GameSession.SlotCount);
    }

    public static bool IsTutorialDone(int slot)
    {
        return PlayerPrefs.GetInt(TutorialDoneKey(slot), 0) == 1;
    }

    public static void SetTutorialDone(int slot, bool done)
    {
        string key = TutorialDoneKey(slot);
        if (done)
        {
            PlayerPrefs.SetInt(key, 1);
        }
        else
        {
            PlayerPrefs.DeleteKey(key);
        }
        PlayerPrefs.Save();
    }

    /// <summary>ล้างสถานะ tutorial ของช่อง (เรียกตอนเริ่มเกมใหม่)</summary>
    public static void ResetTutorialForSlot(int slot)
    {
        PlayerPrefs.DeleteKey(TutorialDoneKey(slot));
        PlayerPrefs.Save();
    }

    private enum Stage
    {
        Hidden,
        Shelf,
        Shipping,
        EndDay
    }

    public const string DefaultArrowResourcePath = "Tutorial/TutorialArrow";

    [Header("Tutorial")]
    [Tooltip("วันที่ใช้แสดง tutorial (ปกติคือ Day 1)")]
    [Min(1)] public int tutorialDay = 1;

    [Tooltip("Prefab ลูกศรที่ใช้แสดง (เว้นว่าง = โหลดจาก Resources/Tutorial/TutorialArrow)")]
    public GameObject arrowPrefab;

    [Tooltip("ความสูงของลูกศรเหนือจุดเป้าหมาย (world units)")]
    [Min(0f)] public float arrowHeight = 2.1f;

    [Tooltip("ระยะเวลารีเฟรชตำแหน่งเป้าหมาย (วินาที)")]
    [Min(0.25f)] public float targetRefreshInterval = 1.5f;

    [Header("Overrides (เว้นว่าง = หาอัตโนมัติ)")]
    public Transform shelfTargetOverride;
    public Transform shippingTargetOverride;
    public Transform endDayTargetOverride;

    private GameObject arrowRoot;
    private Stage stage = Stage.Hidden;

    private bool tutorialActive;
    private bool firstShipmentDone;
    private bool initialized;

    private bool dayEventsSubscribed;
    private bool scoreEventSubscribed;
    private bool pickupEventSubscribed;

    private float nextTargetRefresh;

    private IEnumerator Start()
    {
        // รอ 2 เฟรม: เฟรมแรกให้ manager เริ่มทำงาน และให้ GameplaySaveLoader โหลดเซฟลง ScoreManager เสร็จก่อน
        yield return null;
        yield return null;
        Initialize();
    }

    private void Initialize()
    {
        if (initialized) return;
        initialized = true;

        GameDayManager dayManager = GameDayManager.Instance;
        if (dayManager == null)
        {
            enabled = false;
            return;
        }

        int slot = GameSession.CurrentSlot;

        if (IsTutorialDone(slot))
        {
            enabled = false;
            return;
        }

        // ถ้าโหลดเซฟที่ผ่าน Day 1 ไปแล้ว ไม่ต้องแสดง tutorial อีก
        if (dayManager.currentDay != tutorialDay)
        {
            SetTutorialDone(slot, true);
            enabled = false;
            return;
        }

        tutorialActive = true;
        SpawnArrow();
        SubscribeEvents();

        int shipped = dayManager.ShippedToday;
        int required = dayManager.RequiredShippedToday;

        firstShipmentDone = shipped > 0;

        if (required > 0 && shipped >= required)
        {
            SetStage(Stage.EndDay);
        }
        else if (shipped > 0)
        {
            SetStage(Stage.Hidden);
        }
        else
        {
            SetStage(Stage.Shelf);
        }
    }

    private void Update()
    {
        if (!tutorialActive || arrowRoot == null) return;

        SubscribeEvents();

        if (Time.unscaledTime >= nextTargetRefresh)
        {
            nextTargetRefresh = Time.unscaledTime + targetRefreshInterval;
            ApplyStageTarget();
        }
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    // ------------------------------------------------------------------
    // Events
    // ------------------------------------------------------------------

    private void SubscribeEvents()
    {
        if (!dayEventsSubscribed && GameDayManager.Instance != null)
        {
            GameDayManager.Instance.OnDayStarted += HandleDayStarted;
            GameDayManager.Instance.OnDayEnded += HandleDayEnded;
            dayEventsSubscribed = true;
        }

        if (!scoreEventSubscribed && ScoreManager.Instance != null)
        {
            ScoreManager.Instance.OnDailyStatsChanged += HandleDailyStatsChanged;
            scoreEventSubscribed = true;
        }

        if (!pickupEventSubscribed)
        {
            PlayerPickupSystem.OnObjectPickedUp += HandleObjectPickedUp;
            pickupEventSubscribed = true;
        }
    }

    private void UnsubscribeEvents()
    {
        if (dayEventsSubscribed && GameDayManager.Instance != null)
        {
            GameDayManager.Instance.OnDayStarted -= HandleDayStarted;
            GameDayManager.Instance.OnDayEnded -= HandleDayEnded;
        }
        dayEventsSubscribed = false;

        if (scoreEventSubscribed && ScoreManager.Instance != null)
        {
            ScoreManager.Instance.OnDailyStatsChanged -= HandleDailyStatsChanged;
        }
        scoreEventSubscribed = false;

        if (pickupEventSubscribed)
        {
            PlayerPickupSystem.OnObjectPickedUp -= HandleObjectPickedUp;
        }
        pickupEventSubscribed = false;
    }

    private void HandleObjectPickedUp(GameObject pickedUp)
    {
        if (!tutorialActive || pickedUp == null) return;
        if (stage != Stage.Shelf) return;

        PackageBox box = pickedUp.GetComponent<PackageBox>();
        if (box == null)
        {
            box = pickedUp.GetComponentInParent<PackageBox>();
        }

        if (box == null) return;

        SetStage(Stage.Shipping);
    }

    private void HandleDailyStatsChanged(DailyStatisticsData stats)
    {
        if (!tutorialActive || stats == null) return;

        GameDayManager dayManager = GameDayManager.Instance;
        if (dayManager == null) return;

        int shipped = stats.TotalShippedToday;
        int required = dayManager.RequiredShippedToday;

        if (shipped > 0)
        {
            firstShipmentDone = true;
        }

        if (required > 0 && shipped >= required)
        {
            if (stage != Stage.EndDay)
            {
                SetStage(Stage.EndDay);
            }
            return;
        }

        // ส่งของสำเร็จครั้งแรกแล้ว แต่ยังไม่ครบโควต้า → ซ่อนลูกศร
        if (firstShipmentDone && stage == Stage.Shipping)
        {
            SetStage(Stage.Hidden);
        }
    }

    private void HandleDayStarted(int newDay)
    {
        if (!tutorialActive) return;

        if (newDay != tutorialDay)
        {
            MarkTutorialDone();
        }
    }

    private void HandleDayEnded(int completedDay)
    {
        if (!tutorialActive) return;

        if (completedDay >= tutorialDay)
        {
            MarkTutorialDone();
        }
    }

    private void MarkTutorialDone()
    {
        tutorialActive = false;
        SetStage(Stage.Hidden);
        SetTutorialDone(GameSession.CurrentSlot, true);
    }

    // ------------------------------------------------------------------
    // Stage / Target
    // ------------------------------------------------------------------

    private void SetStage(Stage newStage)
    {
        stage = newStage;

        if (newStage == Stage.Hidden)
        {
            HideArrow();
            return;
        }

        ApplyStageTarget();
    }

    private void ApplyStageTarget()
    {
        if (arrowRoot == null || stage == Stage.Hidden) return;

        if (!TryResolveStageTarget(out Vector3 targetPoint))
        {
            HideArrow();
            return;
        }

        arrowRoot.transform.position = targetPoint + Vector3.up * arrowHeight;
        arrowRoot.transform.rotation = Quaternion.identity;
        arrowRoot.SetActive(true);
    }

    private bool TryResolveStageTarget(out Vector3 targetPoint)
    {
        switch (stage)
        {
            case Stage.Shelf:
                return TryResolveShelfTarget(out targetPoint);

            case Stage.Shipping:
                return TryResolveShippingTarget(out targetPoint);

            case Stage.EndDay:
                return TryResolveEndDayTarget(out targetPoint);

            default:
                targetPoint = Vector3.zero;
                return false;
        }
    }

    private bool TryResolveShelfTarget(out Vector3 targetPoint)
    {
        if (shelfTargetOverride != null)
        {
            targetPoint = shelfTargetOverride.position;
            return true;
        }

        ItemSpawner[] spawners = FindObjectsByType<ItemSpawner>();
        ItemSpawner best = null;

        foreach (ItemSpawner spawner in spawners)
        {
            if (spawner == null || !spawner.isActiveAndEnabled) continue;

            if (best == null)
            {
                best = spawner;
                continue;
            }

            bool spawnerIsSwitch = spawner.name.IndexOf("Switch", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool bestIsSwitch = best.name.IndexOf("Switch", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (spawnerIsSwitch && !bestIsSwitch)
            {
                best = spawner;
            }
            else if (spawnerIsSwitch == bestIsSwitch && GetSlotCount(spawner) > GetSlotCount(best))
            {
                best = spawner;
            }
        }

        if (best == null)
        {
            targetPoint = Vector3.zero;
            return false;
        }

        // ใช้ค่าเฉลี่ยของช่องวางกล่อง เพื่อให้ลูกศรอยู่เหนือชั้นวางจริง
        if (best.spawnSlots != null && best.spawnSlots.Length > 0)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;

            foreach (Transform slot in best.spawnSlots)
            {
                if (slot == null) continue;
                sum += slot.position;
                count++;
            }

            if (count > 0)
            {
                targetPoint = sum / count;
                return true;
            }
        }

        targetPoint = best.transform.position;
        return true;
    }

    private static int GetSlotCount(ItemSpawner spawner)
    {
        return spawner != null && spawner.spawnSlots != null ? spawner.spawnSlots.Length : 0;
    }

    private bool TryResolveShippingTarget(out Vector3 targetPoint)
    {
        if (shippingTargetOverride != null)
        {
            targetPoint = shippingTargetOverride.position;
            return true;
        }

        ShippingDropPoint[] points = FindObjectsByType<ShippingDropPoint>();
        ShippingDropPoint best = null;
        float bestDistance = float.MaxValue;

        Vector3 playerPosition = PlayerPickupSystem.Instance != null
            ? PlayerPickupSystem.Instance.transform.position
            : Vector3.zero;

        foreach (ShippingDropPoint point in points)
        {
            if (point == null || !point.isActiveAndEnabled || !point.gameObject.activeInHierarchy) continue;

            float distance = (point.transform.position - playerPosition).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = point;
            }
        }

        if (best == null)
        {
            targetPoint = Vector3.zero;
            return false;
        }

        targetPoint = best.transform.position;
        return true;
    }

    private bool TryResolveEndDayTarget(out Vector3 targetPoint)
    {
        if (endDayTargetOverride != null)
        {
            targetPoint = endDayTargetOverride.position;
            return true;
        }

        EndDayInteractable[] interactables = FindObjectsByType<EndDayInteractable>();
        EndDayInteractable best = null;
        float bestDistance = float.MaxValue;

        Vector3 playerPosition = PlayerPickupSystem.Instance != null
            ? PlayerPickupSystem.Instance.transform.position
            : Vector3.zero;

        foreach (EndDayInteractable interactable in interactables)
        {
            if (interactable == null || !interactable.isActiveAndEnabled) continue;

            float distance = (interactable.transform.position - playerPosition).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = interactable;
            }
        }

        if (best == null)
        {
            targetPoint = Vector3.zero;
            return false;
        }

        targetPoint = best.transform.position;
        return true;
    }

    private void HideArrow()
    {
        if (arrowRoot != null)
        {
            arrowRoot.SetActive(false);
        }
    }

    // ------------------------------------------------------------------
    // Arrow Spawning
    // ------------------------------------------------------------------

    private void SpawnArrow()
    {
        GameObject prefab = arrowPrefab;

        if (prefab == null)
        {
            prefab = Resources.Load<GameObject>(DefaultArrowResourcePath);
        }

        if (prefab == null)
        {
            Debug.LogWarning("[TutorialGuideController] Arrow prefab not found (Resources/" + DefaultArrowResourcePath + ")", this);
            return;
        }

        arrowRoot = Instantiate(prefab);
        arrowRoot.name = prefab.name + " (Instance)";
        arrowRoot.SetActive(false);
    }
}