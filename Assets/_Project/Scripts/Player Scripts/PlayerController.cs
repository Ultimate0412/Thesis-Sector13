using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(PlayerStats))]
public class PlayerController : MonoBehaviour
{   
    private PlayerStateBase currentState;
    public IdleState idleState;
    public WalkState walkState;
    public RunState runState;

    [Header("Movement Speeds")]
    public float walkSpeed = 4f;
    public float runSpeed = 7f;
    public float jumpHeight = 1.2f;

    [Header("Ground Check Settings")]
    public LayerMask groundMask = ~0;
    public float groundCheckDistance = 0.15f;
    [SerializeField] private bool _isGrounded;
    public bool isGrounded => _isGrounded;

    [Header("Camera Settings")]
    public Transform playerCamera;
    public float lookSpeed = 2f;
    public float lookXLimit = 45f;

    [Header("Animation Settings (ช่องสำหรับใส่ชื่อพารามิเตอร์ท่าทาง)")]
    [Tooltip("ชื่อ Parameter ชนิด Float สำหรับความเร็วในการเคลื่อนไหว (Speed)")]
    public string speedParamName = "Speed";
    [Tooltip("ชื่อ Parameter ชนิด Bool สถานะอยู่บนพื้น (IsGrounded)")]
    public string isGroundedParamName = "IsGrounded";
    [Tooltip("ชื่อ Trigger สำหรับท่ากระโดด (Jump)")]
    public string jumpTriggerName = "Jump";

    [Header("Audio Settings")]
    public AudioSource audioSource;
    public AudioClip walkStepSound;
    public AudioClip runStepSound;
    public AudioClip jumpSound;
    public AudioClip landSound;
    public float walkStepInterval = 0.5f;
    public float runStepInterval = 0.32f;

    [HideInInspector] public Rigidbody rb;
    [HideInInspector] public CapsuleCollider capsuleCollider;
    [HideInInspector] public PlayerStats stats;
    [HideInInspector] public float rotationX = 0f;
    [HideInInspector] public float rotationY = 0f;

    // Movement vectors
    private Vector3 targetMoveDirection = Vector3.zero;
    private bool jumpRequested = false;

    // Audio states
    private float stepTimer = 0f;
    private bool wasGrounded = true;

    // Animator parameter ที่มีจริงใน controller (กัน error "Parameter does not exist" ทุกเฟรม)
    private bool speedParamValid;
    private bool groundedParamValid;
    private bool jumpTriggerValid;

    // States

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        capsuleCollider = GetComponent<CapsuleCollider>();
        stats = GetComponent<PlayerStats>();

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
        }

        if (GetComponent<PlayerCombatSystem>() == null)
        {
            gameObject.AddComponent<PlayerCombatSystem>();
        }

        // ตั้งค่า Rigidbody สำหรับ First-Person Controller
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        // ป้องกันตัวละครติดขอบกำแพงเวลาเดินเบียดหรือกระโดดชนผนัง
        if (capsuleCollider.sharedMaterial == null)
        {
            PhysicsMaterial frictionless = new PhysicsMaterial("PlayerFrictionless")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            capsuleCollider.sharedMaterial = frictionless;
        }

        // สร้าง States (Idle, Walk, Run)
        idleState = new IdleState(this);
        walkState = new WalkState(this);
        runState = new RunState(this);
    }

    private void Start()
    {
        rotationY = transform.eulerAngles.y;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        ValidateAnimatorParameters();
        SwitchState(idleState);
    }

    /// <summary>ตรวจชื่อ parameter ครั้งเดียวตอนเริ่ม — Animator ที่ไม่มี param จะได้ไม่ log error ทุกเฟรม</summary>
    private void ValidateAnimatorParameters()
    {
        var animator = stats != null ? stats.playerAnimator : null;
        speedParamValid = HasParameter(animator, speedParamName);
        groundedParamValid = HasParameter(animator, isGroundedParamName);
        jumpTriggerValid = HasParameter(animator, jumpTriggerName);
    }

    private static bool HasParameter(Animator animator, string paramName)
    {
        if (animator == null || string.IsNullOrEmpty(paramName)) return false;
        var parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
            if (parameters[i].name == paramName) return true;
        return false;
    }

    private void Update()
    {
        // หากผู้เล่นตายแล้ว หรือเกมหยุดเวลา (Pause/สรุปผล) ให้หยุดรับอินพุต
        if (stats != null && stats.IsDead) return;
        if (Time.timeScale <= 0f) return;

        // ล็อกเคอร์เซอร์กลับมาเมื่อคลิกในจอเล่นเกม (หากไม่ได้เปิดเมนูปั๊มตราหรือหน้าต่างสรุปผล)
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        {
            bool isMenuOpen = (StampUIController.Instance != null &&
                               StampUIController.Instance.stampMenuPanel != null &&
                               StampUIController.Instance.stampMenuPanel.activeSelf) ||
                              (DailySummaryUI.Instance != null &&
                               DailySummaryUI.Instance.IsSummaryOpen);
            if (!isMenuOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        HandleCameraLook();
        CheckGrounded();

        // ปลดล็อก cursor ด้วย Esc เพื่อให้กดปุ่ม HUD (เช่น END DAY) ได้
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            bool isMenuOpen = (StampUIController.Instance != null && StampUIController.Instance.IsMenuOpen) ||
                              (DailySummaryUI.Instance != null && DailySummaryUI.Instance.IsSummaryOpen);
            if (!isMenuOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        // ตรวจสอบการกดปุ่มกระโดดใน Update เพื่อไม่ให้พลาด input ในแต่ละเฟรม
        if (Input.GetKeyDown(KeyCode.Space) && _isGrounded)
        {
            jumpRequested = true;
            if (jumpSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(jumpSound);
            }
            if (jumpTriggerValid && stats != null && stats.playerAnimator != null)
            {
                stats.playerAnimator.SetTrigger(jumpTriggerName);
            }
        }

        currentState?.UpdateState();
        UpdateMovementAnimations();
        HandleFootstepAudio();
    }

    private void FixedUpdate()
    {
        if (stats != null && stats.IsDead) return;
        ApplyPhysicsMovement();
    }

    private void LateUpdate()
    {
        if (stats != null && stats.IsDead) return;
        ApplyLookRotation();
    }

    private void UpdateMovementAnimations()
    {
        if (stats == null || stats.playerAnimator == null) return;

        if (speedParamValid)
        {
            stats.playerAnimator.SetFloat(speedParamName, targetMoveDirection.magnitude);
        }
        if (groundedParamValid)
        {
            stats.playerAnimator.SetBool(isGroundedParamName, _isGrounded);
        }
    }

    public void SwitchState(PlayerStateBase newState)
    {
        currentState?.Exit();
        currentState = newState;
        currentState?.Enter();
    }

    private void HandleCameraLook()
    {
        if (playerCamera == null) return;
        if (Time.timeScale <= 0f) return;

        bool isMenuOpen = (StampUIController.Instance != null && StampUIController.Instance.IsMenuOpen) ||
                          (DailySummaryUI.Instance != null && DailySummaryUI.Instance.IsSummaryOpen);
        if (isMenuOpen) return;

        rotationX += -Input.GetAxis("Mouse Y") * lookSpeed;
        rotationX = Mathf.Clamp(rotationX, -lookXLimit, lookXLimit);

        rotationY += Input.GetAxis("Mouse X") * lookSpeed;
        rotationY = Mathf.Repeat(rotationY + 180f, 360f) - 180f;
    }

    private void ApplyLookRotation()
    {
        if (playerCamera == null) return;

        transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
        playerCamera.localRotation = Quaternion.Euler(rotationX, 0f, 0f);
    }

    private void CheckGrounded()
    {
        if (capsuleCollider == null) return;

        Vector3 origin = transform.position + capsuleCollider.center;
        float radius = capsuleCollider.radius * 0.9f;
        float castDistance = (capsuleCollider.height * 0.5f) - radius + groundCheckDistance;

        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, Vector3.down, castDistance, groundMask, QueryTriggerInteraction.Ignore);
        _isGrounded = false;
        foreach (var hit in hits)
        {
            if (hit.collider != capsuleCollider && !hit.collider.transform.IsChildOf(transform))
            {
                _isGrounded = true;
                break;
            }
        }

        if (!wasGrounded && _isGrounded && landSound != null && audioSource != null)
        {
            audioSource.PlayOneShot(landSound);
        }
        wasGrounded = _isGrounded;
    }

    private void HandleFootstepAudio()
    {
        if (!_isGrounded || audioSource == null) return;

        float moveSpeed = new Vector3(targetMoveDirection.x, 0f, targetMoveDirection.z).magnitude;
        if (moveSpeed < 0.1f)
        {
            stepTimer = 0f;
            return;
        }

        bool isRunningNow = currentState == runState || moveSpeed > walkSpeed + 0.5f;
        AudioClip clip = isRunningNow && runStepSound != null ? runStepSound : walkStepSound;
        float interval = isRunningNow ? runStepInterval : walkStepInterval;

        stepTimer -= Time.deltaTime;
        if (stepTimer <= 0f)
        {
            if (clip != null) audioSource.PlayOneShot(clip);
            stepTimer = interval;
        }
    }

    // เรียกใช้โดยแต่ละ State เพื่อกำหนดทิศทางและความเร็วที่ต้องการเคลื่อนที่
    public void ApplyMovement(float speed)
    {
        float curSpeedX = Input.GetAxisRaw("Vertical");
        float curSpeedY = Input.GetAxisRaw("Horizontal");

        Quaternion yawRotation = Quaternion.Euler(0f, rotationY, 0f);
        Vector3 forward = yawRotation * Vector3.forward;
        Vector3 right = yawRotation * Vector3.right;

        Vector3 inputDir = (forward * curSpeedX) + (right * curSpeedY);
        if (inputDir.sqrMagnitude > 1f)
        {
            inputDir.Normalize();
        }

        targetMoveDirection = inputDir * speed;
    }

    private void ApplyPhysicsMovement()
    {
#if UNITY_6000_0_OR_NEWER
        Vector3 currentVel = rb.linearVelocity;
#else
        Vector3 currentVel = rb.velocity;
#endif

        // ทำการกระโดด
        if (jumpRequested)
        {
            float jumpVelocity = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * jumpHeight);
            currentVel.y = jumpVelocity;
            jumpRequested = false;
        }

        // ควบคุมความเร็วแนวราบ (X และ Z)
        currentVel.x = targetMoveDirection.x;
        currentVel.z = targetMoveDirection.z;

#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = currentVel;
#else
        rb.velocity = currentVel;
#endif
    }

    private void OnDrawGizmosSelected()
    {
        if (capsuleCollider == null) return;

        Gizmos.color = _isGrounded ? Color.green : Color.red;
        Vector3 origin = transform.position + capsuleCollider.center;
        float radius = capsuleCollider.radius * 0.9f;
        float castDistance = (capsuleCollider.height * 0.5f) - radius + groundCheckDistance;
        Gizmos.DrawWireSphere(origin + Vector3.down * castDistance, radius);
    }
}