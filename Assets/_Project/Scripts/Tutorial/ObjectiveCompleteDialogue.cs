using System.Collections;
using UnityEngine;

/// <summary>
/// เล่นบทสนทนาเมื่อผู้เล่นส่งพัสดุครบโควต้าขั้นต่ำของวัน
/// - ตั้งค่าข้อความได้รายวันผ่าน DayConfig.objectiveCompleteDialogue
/// - เล่นเพียงครั้งเดียวต่อวัน
/// - ไม่ตัดบทสนทนาที่กำลังเล่นอยู่ (ต่อคิวแทน)
/// </summary>
public class ObjectiveCompleteDialogue : MonoBehaviour
{
    private bool playedToday;
    private Coroutine pendingPlay;

    private bool dayEventsSubscribed;
    private bool scoreEventSubscribed;

    private IEnumerator Start()
    {
        // รอ 1 เฟรมให้ manager ทั้งหมดเริ่มทำงานครบ
        yield return null;

        SubscribeEvents();
        TryTriggerIfComplete();
    }

    private void Update()
    {
        SubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
        StopPendingPlay();
    }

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
    }

    private void HandleDailyStatsChanged(DailyStatisticsData stats)
    {
        TryTrigger(stats);
    }

    private void HandleDayStarted(int newDay)
    {
        playedToday = false;
        StopPendingPlay();
    }

    private void HandleDayEnded(int completedDay)
    {
        StopPendingPlay();
    }

    private void TryTriggerIfComplete()
    {
        ScoreManager scoreManager = ScoreManager.Instance;
        if (scoreManager == null) return;

        TryTrigger(scoreManager.CurrentDayStats);
    }

    private void TryTrigger(DailyStatisticsData stats)
    {
        if (playedToday || stats == null) return;

        GameDayManager dayManager = GameDayManager.Instance;
        if (dayManager == null) return;

        int required = dayManager.RequiredShippedToday;
        if (required <= 0) return;

        if (stats.TotalShippedToday < required) return;

        playedToday = true;
        BeginPlay(dayManager.currentDay);
    }

    private void BeginPlay(int day)
    {
        GameDayManager dayManager = GameDayManager.Instance;
        DayConfig config = dayManager != null ? dayManager.GetDayConfig(day) : null;
        DayDialogueSettings settings = config != null ? config.objectiveCompleteDialogue : null;

        if (settings == null || !settings.enableDialogue) return;
        if (settings.lines == null || settings.lines.Length == 0) return;

        StopPendingPlay();
        pendingPlay = StartCoroutine(PlayRoutine(settings, day));
    }

    private IEnumerator PlayRoutine(DayDialogueSettings settings, int day)
    {
        if (settings.startDelay > 0f)
        {
            yield return new WaitForSeconds(settings.startDelay);
        }

        pendingPlay = null;

        // วันอาจเปลี่ยนไปแล้วระหว่างรอ
        if (GameDayManager.Instance == null || GameDayManager.Instance.currentDay != day)
        {
            yield break;
        }

        DialogueManager dialogueManager = DialogueManager.Instance;
        if (dialogueManager == null) yield break;

        dialogueManager.Play(
            settings.speakerName,
            settings.portrait,
            settings.lines,
            settings.charactersPerSecond,
            settings.holdDuration,
            null,
            false);
    }

    private void StopPendingPlay()
    {
        if (pendingPlay == null) return;

        StopCoroutine(pendingPlay);
        pendingPlay = null;
    }
}
