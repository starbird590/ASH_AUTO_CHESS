using UnityEngine;

/// <summary>
/// 全阵营通用子弹投射物。
/// 子弹只追踪并伤害 Launch 时灌入的那个特定目标，防止飞行途中误伤其他碰撞体。
/// </summary>
public class BulletProjectile : MonoBehaviour
{
    [SerializeField, Tooltip("子弹最大寿命，超过后自动销毁，避免内存泄漏。")]
    private float maxLifeTime = 5f;

    private UnitLogic attacker;
    private UnitLogic target;
    private float damage;
    private float penetrationPct;
    private float penetrationFlat;
    private AttackDamageTrack damageTrack;
    private float speed;
    private float lifeTimer;
    private bool launched;
    private UnitLogic.ProjectileLaunchContext launchContext;
    private Vector3 lastFlightDirection;
    private bool targetTrackingLost;

    public void Launch(UnitLogic.ProjectileLaunchContext context)
    {
        if (context == null)
        {
            return;
        }

        launchContext = context;
        attacker = context.attacker;
        target = context.target;
        this.damage = context.damage;
        penetrationPct = context.penetrationPct;
        penetrationFlat = context.penetrationFlat;
        damageTrack = context.damageTrack;
        speed = Mathf.Max(0.01f, context.projectileSpeed);
        Vector3 initialDirection = context.targetPositionAtLaunch - transform.position;
        lastFlightDirection = initialDirection.sqrMagnitude > 0.000001f ? initialDirection.normalized : Vector3.right;
        targetTrackingLost = target == null || !target.IsAlive || !target.gameObject.activeInHierarchy;
        lifeTimer = 0f;
        launched = true;
    }

    private void Update()
    {
        if (!launched)
        {
            return;
        }

        lifeTimer += Time.deltaTime;
        if (lifeTimer >= maxLifeTime)
        {
            Destroy(gameObject);
            return;
        }

        if (!targetTrackingLost && target != null && target.IsAlive && target.gameObject.activeInHierarchy)
        {
            Vector3 direction = target.transform.position - transform.position;
            if (direction.sqrMagnitude > 0.000001f)
            {
                lastFlightDirection = direction.normalized;
            }

            transform.position = Vector3.MoveTowards(
                transform.position,
                target.transform.position,
                speed * Time.deltaTime);
            return;
        }

        targetTrackingLost = true;
        transform.position += lastFlightDirection * (speed * Time.deltaTime);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryApplyHit(other.GetComponentInParent<UnitLogic>());
    }

    private void OnTriggerEnter(Collider other)
    {
        TryApplyHit(other.GetComponentInParent<UnitLogic>());
    }

    private void TryApplyHit(UnitLogic hitUnit)
    {
        if (!launched || hitUnit == null || hitUnit != target)
        {
            return;
        }

        if (target != null && target.IsAlive && target.gameObject.activeInHierarchy)
        {
            if (launchContext != null)
            {
                launchContext.ResolveHit(target);
            }
            else
            {
                target.ReceiveDamage(damage, penetrationPct, penetrationFlat, damageTrack, null);
            }
        }

        Destroy(gameObject);
    }
}
