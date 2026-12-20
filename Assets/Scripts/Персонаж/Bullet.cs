using UnityEngine;

public class Bullet : MonoBehaviour
{
    public float speed = 10f;  // Скорость полета
    public float lifetime = 5f; 
    public int damage = 10; 
    [SerializeField, Min(0)] private float tracerLength = 2.4f;
    private Vector2 direction;
    private Vector3 origin;
    private LineRenderer tracer;
    private static ParticleSystem sparks;
    private LayerMask enemyMask;  // Маска врагов
    private Rigidbody2D rb;
    private GameObject sourceEnemy;  // Враг, выстреливший пулю

    private void Start()
    {
        enemyMask = LayerMask.GetMask("Enemy");
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f; 
        Destroy(gameObject, lifetime);

        origin = transform.position;
        if (tracerLength <= 0f || !TryGetComponent(out SpriteRenderer sprite)) return;

        tracer = new GameObject("Tracer").AddComponent<LineRenderer>();
        tracer.transform.SetParent(transform, false);
        tracer.sharedMaterial = sprite.sharedMaterial;
        tracer.sortingLayerID = sprite.sortingLayerID;
        tracer.sortingOrder = sprite.sortingOrder - 1;
        tracer.startWidth = 0.2f;
        tracer.endWidth = 0.04f;
        tracer.startColor = new Color(1f, 1f, 0.85f);
        tracer.endColor = new Color(1f, 0.46f, 0.03f, 0.3f);
    }

    private void LateUpdate()
    {
        if (tracer == null) return;
        Vector3 head = transform.position;
        tracer.SetPosition(0, head);
        tracer.SetPosition(1, Vector3.MoveTowards(head, origin, tracerLength));
    }

    public void SetDirection(Vector2 dir)
    {
        rb = GetComponent<Rigidbody2D>();
        direction = dir.normalized;
        rb.linearVelocity = direction * speed;
    }

    public void SetSourceEnemy(GameObject enemy)
    {
        sourceEnemy = enemy;
    }

    private void OnCollisionEnter2D(Collision2D other)
    {
        if (sourceEnemy != null && other.gameObject == sourceEnemy)
            return;

        if ((enemyMask.value & (1 << other.gameObject.layer)) > 0)
        {
            if (other.gameObject.TryGetComponent<Enemy>(out var enemy))
            {
                enemy.TakeBulletHit(damage, direction);
                EmitSparks(other.GetContact(0).point);
                Debug.Log("Bullet hit enemy with " + damage + " damage");
                Destroy(gameObject);
                return;
            }
        }

        // Проверяем игрока через интерфейс IDamageable
        if (other.gameObject.TryGetComponent<IDamageable>(out var damageable))
        {
            damageable.TakeDamage(damage);
            Debug.Log("Bullet hit player with " + damage + " damage");
            Destroy(gameObject);
            return;
        }

        Destroy(gameObject);
    }

    private void EmitSparks(Vector2 point)
    {
        if (sparks == null)
        {
            if (!TryGetComponent(out SpriteRenderer sprite)) return;
            sparks = new GameObject("Bullet impacts").AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.16f);
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1, 1, 0));

            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 4f;
            renderer.velocityScale = 0f;
            renderer.sharedMaterial = sprite.sharedMaterial;
            renderer.sortingLayerID = sprite.sortingLayerID;
            renderer.sortingOrder = sprite.sortingOrder + 3;
            sparks.Play();
        }

        const int count = 13;
        for (int i = 0; i < count; i++)
        {
            Vector3 outward = Quaternion.Euler(0, 0, i * 360f / count) * (Vector3)direction;
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = point,
                velocity = outward * (4.5f + i % 4) - (Vector3)direction,
                startColor = i % 2 == 0 ? new Color(1f, 1f, 0.78f) : new Color(1f, 0.49f, 0.06f)
            }, 1);
        }
    }
}
