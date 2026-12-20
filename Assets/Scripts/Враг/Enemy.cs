using UnityEngine;
using UnityEngine.AI;
using System.Collections;
public enum AttackType { Melee, Ranged }

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(DropItems))]
public class Enemy : MonoBehaviour
{
    [Header("Health & Damage")]
    [SerializeField] private float maxHealth = 50f;
    [SerializeField] private float attackDamage = 10f;
    [SerializeField] private float attackCooldown = 1.2f;
    [SerializeField] private AttackType attackType = AttackType.Melee;

    [Header("Ranged Attack")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private Transform bulletSpawnPoint;

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 1.8f;
    [SerializeField] private float chaseSpeed = 3.5f;
    [SerializeField, Min(0)] private float bulletPushDistance = 0.26f;
    private const float PushDuration = 0.1f;
    private Vector2 pushOffset;
    private float pushTime;
    private static Sprite poolSprite;
    
    [Header("Патруль / Блуждание")]
    [Tooltip("Радиус, в пределах которого враг будет случайно блуждать по NavMesh, если у него нет патрульных точек.")]
    [SerializeField] private float wanderRadius = 8f;

    [Tooltip("Минимальная дистанция от текущей позиции до выбранной точки блуждания (чтобы не выбирать слишком близкие точки).")]
    [SerializeField] private float wanderMinDistance = 2f;

    [Tooltip("Максимальное число попыток найти корректную точку на NavMesh.")]
    [SerializeField] private int wanderAttempts = 20;

    [Header("Detection")]
    [SerializeField] private float detectionRange = 8f;
    [SerializeField] private float attackRange = 1.3f;
    [SerializeField] private float rangedAttackRange = 4f;

    [Header("Patrol")]
    [SerializeField] private bool usePatrol = true;
    [SerializeField] private Transform[] patrolPoints;
    [SerializeField] private bool loopPatrol = true;
    [SerializeField] private float waitAtPoint = 1f;

    [Header("Debug")]
    [SerializeField] private bool showGizmos = true;

    private NavMeshAgent agent;
    private bool CanNavigate => agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
    private Rigidbody2D rb2d;
    private Animator animator;
    [Header("Анимации")]
    [Tooltip("Имя триггера аниматора для ближней атаки.")]
    [SerializeField] private string meleeAttackTrigger = "Attack";
    private static readonly int WalkHash = Animator.StringToHash("isWalking");
    public Transform PlayerTransform { get; private set; }
    private Vector2 homePosition;

    public IdleState IdleState { get; private set; }
    public PatrolState PatrolState { get; private set; }
    public ChaseState ChaseState { get; private set; }
    public AttackState AttackState { get; private set; }
    public RangeAttackState RangeAttackState { get; private set; }
    public ReturnState ReturnState { get; private set; }

    public EnemyState CurrentAttackState 
    { 
        get { return attackType == AttackType.Melee ? AttackState : (EnemyState)RangeAttackState; } 
    }

    public float CurrentAttackRange
    {
        get { return attackType == AttackType.Melee ? attackRange : rangedAttackRange; }
    }

    private EnemyStateMachine stateMachine;
    private float currentHealth;
    private SpriteRenderer[] spriteRenderers;
    private Color[] originalColors;
    private Material[] originalMaterials;
    private Material flashMaterial;
    private Coroutine flashRoutine;
    private DropItems dropItems;
    private bool isPlayerInMeleeRange = false;

    public bool UsePatrol => usePatrol;  
    public Transform[] PatrolPoints => patrolPoints; 
    public float RangedAttackRange => rangedAttackRange;
    public float PatrolSpeed => patrolSpeed;
    public float ChaseSpeed => chaseSpeed;
    public float AttackDamage => attackDamage;
    public float AttackCooldown => attackCooldown;
    public float DetectionRange => detectionRange;
    public float AttackRange => attackRange;
    public float WaitAtPoint => waitAtPoint;
    public bool LoopPatrol => loopPatrol;
    public GameObject BulletPrefab => bulletPrefab;
    public Transform BulletSpawnPoint => bulletSpawnPoint;
    public AttackType AttackTypeEnum => attackType;

    public bool CanSeePlayer => PlayerInRange(detectionRange);
    public bool CanAttackPlayer => PlayerInRange(CurrentAttackRange);
    public bool IsPlayerInMeleeRange => isPlayerInMeleeRange;

    private bool PlayerInRange(float range)
    {
        return PlayerTransform != null && 
               Vector2.Distance(transform.position, PlayerTransform.position) <= range;
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        rb2d = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();
        spriteRenderers = GetComponentsInChildren<SpriteRenderer>();
        originalColors = new Color[spriteRenderers.Length];
        originalMaterials = new Material[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            if (spriteRenderers[i] != null)
            {
                originalColors[i] = spriteRenderers[i].color;
                originalMaterials[i] = spriteRenderers[i].material;
            }
        }
        try { rb2d.freezeRotation = true; } catch {}
        agent.updateRotation = false;
        try { agent.updateUpAxis = false; } catch {}
        try { agent.updatePosition = false; } catch {}
        try { agent.baseOffset = 0f; } catch {}
        // Убираем инерцию для мгновенного разгона и торможения
        agent.acceleration = 100f;
    }

    private void Start()
    {
        // Apply difficulty modifiers from SettingsManager (if available)
        if (SettingsManager.Instance != null)
        {
            maxHealth = SettingsManager.Instance.GetEnemyHP(Mathf.RoundToInt(maxHealth));
            attackDamage = SettingsManager.Instance.GetEnemyAttack(Mathf.RoundToInt(attackDamage));
        }

        currentHealth = maxHealth;
        homePosition = (Vector2)transform.position;
        dropItems = GetComponent<DropItems>();
        PlayerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
        stateMachine = new EnemyStateMachine();
        IdleState = new IdleState(this, stateMachine);
        PatrolState = new PatrolState(this, stateMachine, patrolPoints);
        ChaseState = new ChaseState(this, stateMachine);
        AttackState = new AttackState(this, stateMachine);
        RangeAttackState = new RangeAttackState(this, stateMachine);
        ReturnState = new ReturnState(this, stateMachine, homePosition);

        if (usePatrol && patrolPoints != null && patrolPoints.Length > 0)
            stateMachine.Initialize(PatrolState);
        else
            stateMachine.Initialize(IdleState);
    }

    private void Update()
    {
        if (currentHealth <= 0 || pushTime > 0f) return;
        stateMachine.CurrentState.LogicUpdate();
        FaceMovementDirection();
    }

    private void FixedUpdate()
    {
        if (pushTime > 0f)
        {
            float before = pushTime / PushDuration;
            pushTime = Mathf.Max(0f, pushTime - Time.fixedDeltaTime);
            float after = pushTime / PushDuration;
            Vector2 step = pushOffset * (before * before - after * after);
            if (CanNavigate)
            {
                agent.nextPosition = transform.position;
                agent.Move(step);
                rb2d.MovePosition(agent.nextPosition);
            }
            else
            {
                rb2d.MovePosition(rb2d.position + step);
            }

            return;
        }

        if (currentHealth <= 0) return;
        stateMachine.CurrentState.PhysicsUpdate();
        if (CanNavigate && rb2d != null)
        {
            float syncDistance = Mathf.Max(0.5f, agent.radius * 0.5f);
            if (Vector3.Distance(transform.position, agent.nextPosition) > syncDistance)
            {
                agent.nextPosition = transform.position;
            }

            Vector3 next = agent.nextPosition;
            rb2d.MovePosition(new Vector2(next.x, next.y));
        }
    }
    public void MoveTowards(Vector3 target, float speed)
    {
        if (!CanNavigate) return;
        agent.speed = speed;
        agent.isStopped = false;
        agent.SetDestination(new Vector3(target.x, target.y, 0f));
        animator.SetBool(WalkHash, true);
    }

    public void TriggerMeleeAttack()
    {
        if (!string.IsNullOrEmpty(meleeAttackTrigger))
            animator.SetTrigger(meleeAttackTrigger);
    }

    public void SetPlayerInMeleeRange(bool value)
    {
        isPlayerInMeleeRange = value;
        if (value)
        {
            stateMachine.ChangeState(AttackState);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            isPlayerInMeleeRange = true;
            stateMachine?.ChangeState(AttackState);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            isPlayerInMeleeRange = false;
        }
    }

    public bool TryGetRandomNavMeshPosition(out Vector3 result)
    {
        Vector3 origin = transform.position;
        if (!CanNavigate || wanderRadius <= 0f)
        {
            result = origin;
            return false;
        }

        NavMeshPath path = new();
        for (int i = 0; i < Mathf.Max(1, wanderAttempts); i++)
        {
            float dist = Random.Range(Mathf.Max(0f, wanderMinDistance), wanderRadius);
            Vector2 dir = Random.insideUnitCircle.normalized;
            Vector3 sample = origin + new Vector3(dir.x * dist, dir.y * dist, 0f);

            NavMeshHit hit;
            if (!NavMesh.SamplePosition(sample, out hit, 1.5f, NavMesh.AllAreas))
                continue;

            Vector3 candidate = hit.position;

            if (!agent.CalculatePath(candidate, path) || path.status != NavMeshPathStatus.PathComplete)
                continue;

            float pathLength = 0f;
            Vector3[] corners = path.corners;
            for (int c = 1; c < corners.Length; c++)
                pathLength += Vector3.Distance(corners[c - 1], corners[c]);
            if (pathLength < wanderMinDistance)
                continue;

            result = candidate;
            return true;
        }

        result = origin;
        return false;
    }

    public void Stop()
    {
        if (CanNavigate)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }
        animator.SetBool(WalkHash, false);
    }
    private void FaceMovementDirection()
    {
        if (!CanNavigate) return;
        Vector3 vel = agent.velocity;
        if (vel.sqrMagnitude > 0.01f)
        {
            float angle = Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0, 0, angle);
        }
    }
    public void TakeBulletHit(int amount, Vector2 direction)
    {
        if (currentHealth <= 0) return;
        if (rb2d != null && bulletPushDistance > 0f)
        {
            pushOffset = direction * bulletPushDistance;
            pushTime = PushDuration;
            if (CanNavigate) agent.isStopped = true;
        }
        TakeDamage(amount);
    }

    public void TakeDamage(int amount)
    {
        if (currentHealth <= 0) return; 

        currentHealth -= amount;
        Debug.Log($"{name} получил {amount} урона. Здоровье: {currentHealth}/{maxHealth}");

        if (flashRoutine != null)
        {
            for (int i = 0; i < spriteRenderers.Length; i++)
                if (spriteRenderers[i] != null) spriteRenderers[i].material = originalMaterials[i];
            StopCoroutine(flashRoutine);
        }
        flashRoutine = StartCoroutine(FlashWhite());

        if (currentHealth <= 0)
            Die();
        else
            stateMachine.ChangeState(ChaseState);
    }

    private IEnumerator FlashWhite()
    {
        if (flashMaterial == null)
            flashMaterial = new Material(Shader.Find("Custom/FlashWhite"));

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null) spriteRenderers[i].material = flashMaterial;

        yield return new WaitForSeconds(0.1f);

        for (int i = 0; i < spriteRenderers.Length; i++)
            if (spriteRenderers[i] != null) spriteRenderers[i].material = originalMaterials[i];

        flashRoutine = null;
    }

    private void Die()
    {
        Stop();
        animator.enabled = false;
        Collider2D[] coll2D = GetComponentsInChildren<Collider2D>(true);
        foreach (var c in coll2D)
            c.enabled = false;

        Collider[] coll3D = GetComponentsInChildren<Collider>(true);
        foreach (var c in coll3D)
            c.enabled = false;

        agent.enabled = false;
        if (rb2d != null) rb2d.simulated = false;
        enabled = false;

        if (dropItems != null)
            dropItems.DropEnemyItems(transform.position);

        StartCoroutine(FallAndFade());
    }

    private IEnumerator FallAndFade()
    {
        var pool = new GameObject("Blood pool").AddComponent<SpriteRenderer>();
        pool.transform.SetParent(transform, false);
        pool.transform.localRotation = Quaternion.Euler(0, 0, 90f);
        if (poolSprite == null) poolSprite = CreatePoolSprite();
        pool.sprite = poolSprite;
        pool.sortingLayerID = spriteRenderers[0].sortingLayerID;
        pool.sortingOrder = spriteRenderers[0].sortingOrder - 2;
        foreach (var sprite in spriteRenderers)
            sprite.sortingOrder--;

        Vector3 start = transform.position;
        Vector3 scale = transform.localScale;
        Quaternion rotation = transform.rotation;
        Vector3 impact = pushTime > 0f ? (Vector3)pushOffset : Vector3.zero;
        float turn = Vector3.Dot(transform.up, impact) >= 0f ? 85f : -85f;
        for (float time = 0f; time < 3f; time += Time.deltaTime)
        {
            float fall = Mathf.Clamp01(time / 0.24f);
            float slide = 1f - (1f - fall) * (1f - fall);
            float alpha = 1f - Mathf.InverseLerp(2.35f, 3f, time);
            transform.position = start + impact * (2f * slide);
            transform.rotation = rotation * Quaternion.Euler(0, 0, turn * slide);
            transform.localScale = Vector3.Scale(scale, new Vector3(1f, 1f - 0.42f * fall, 1f));
            pool.transform.localScale = new Vector3(1.85f, 1.45f, 1f) * Mathf.SmoothStep(0f, 1f, time / 0.48f);
            pool.color = new Color(0.65f, 0.025f, 0.09f, 0.88f * alpha);
            Color tint = Color.Lerp(Color.white, new Color(0.54f, 0.36f, 0.42f), fall);
            tint.a = alpha;
            for (int i = 0; i < spriteRenderers.Length; i++)
                spriteRenderers[i].color = originalColors[i] * tint;
            yield return null;
        }
        Destroy(gameObject);
    }

    private static Sprite CreatePoolSprite()
    {
        string[] pixels =
        {
            "...#......###.....",
            ".....##########..#",
            "...############...",
            "..##############..",
            "#################.",
            "..##############..",
            "...############...",
            "#...###########...",
            "..####.######...##",
            "........###......."
        };
        var texture = new Texture2D(pixels[0].Length, pixels.Length, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        for (int y = 0; y < texture.height; y++)
            for (int x = 0; x < texture.width; x++)
                texture.SetPixel(x, y, pixels[y][x] == '#' ? Color.white : Color.clear);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f, 9f);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGizmos) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        if (attackType == AttackType.Melee)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
        else
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, rangedAttackRange);
        }

        if (patrolPoints != null)
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                if (patrolPoints[i] != null)
                    Gizmos.DrawSphere(patrolPoints[i].position, 0.2f);
            }
        }
    }
    
}
