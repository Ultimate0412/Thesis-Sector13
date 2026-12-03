using UnityEngine;

/// <summary>
/// อนิเมชันของลูกศรนำทาง: ลอยขึ้นลงเบา ๆ พร้อมหมุนรอบแกน Y
/// ใช้กับ prefab ลูกศร (TutorialArrow) ที่มี Visual เป็นลูก
/// </summary>
public class TutorialArrowVisual : MonoBehaviour
{
    [Header("Motion")]
    [Tooltip("ระยะลอยขึ้นลง (หน่วย world)")]
    [Min(0f)] public float bobAmplitude = 0.16f;

    [Tooltip("ความเร็วการลอยขึ้นลง")]
    [Min(0f)] public float bobSpeed = 2.2f;

    [Tooltip("ความเร็วการหมุนรอบแกน Y (องศา/วินาที)")]
    public float spinSpeed = 55f;

    private Vector3 baseLocalPosition;
    private float phase;

    private void Awake()
    {
        baseLocalPosition = transform.localPosition;
        phase = Random.Range(0f, Mathf.PI * 2f);
    }

    private void Update()
    {
        float t = Time.time * bobSpeed + phase;

        Vector3 position = baseLocalPosition;
        position.y += Mathf.Sin(t) * bobAmplitude;
        transform.localPosition = position;

        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
    }
}
