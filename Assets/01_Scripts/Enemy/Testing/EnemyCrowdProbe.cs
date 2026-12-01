using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    // 다수 근접 적의 겹침·접근 문제를 재현하고 수치로 보기 위한 테스트용 컴포넌트.
    // 테스트 씬에서만 쓴다. 한 지점에 적을 한꺼번에 스폰하고, 겹침·막힘·공격 가능 수를 화면과 로그에 낸다.
    public class EnemyCrowdProbe : MonoBehaviour
    {
        [Header("Spawn")]
        [SerializeField] private GameObject _enemyPrefab;
        [SerializeField, Min(1)] private int _count = 10;
        [SerializeField, Min(0f)] private float _spawnRadius = 0.3f;
        [SerializeField] private bool _spawnOnStart = true;
        // 스포너 역할을 대신해 스폰한 적에게 넣어 준다. 비우면 슬롯 없이 대상 위치로 접근한다
        [SerializeField] private EnemySlotAllocator _slotAllocator;

        [Header("Metrics")]
        [SerializeField, Min(0.1f)] private float _logInterval = 1f;
        [SerializeField, Min(0.1f)] private float _stuckSeconds = 1.5f;
        [SerializeField, Min(0f)] private float _stuckSpeed = 0.1f;

        private sealed class Entry
        {
            public Transform Transform;
            public NavMeshAgent Agent;
            public EnemyStateMachine Brain;
            public EnemyChase Chase;
            public float StillTime;
            public float OverlapTime;
            public bool OverlappingNow;
        }

        private float _peakOverlapSeconds;
        private float _spawnTime;

        // 공격·경직이 아닌 적이 가져야 할 회피 우선순위 (프리팹 값). 공격·경직 중에는 이보다 낮아야 한다
        [SerializeField] private int _expectedBasePriority = 50;

        // 켜면 파티 멤버를 무적으로 두어 플레이어가 전멸하지 않고 오래 측정할 수 있다
        [SerializeField] private bool _playerInvincible;
        [SerializeField, Min(0.1f)] private float _longOverlapSeconds = 3f;

        [Header("Player Motion (재현용)")]
        [SerializeField] private bool _movePlayer;
        [SerializeField, Min(0f)] private float _moveAmplitude = 6f;
        [SerializeField, Min(0.1f)] private float _movePeriod = 8f;

        private readonly List<Entry> _entries = new List<Entry>();
        private PartyManager _party;
        private Vector3 _playerOrigin;
        private bool _hasOrigin;
        private float _nextLogTime;
        private string _summary = "";

        public int OverlapCount { get; private set; }
        public int AttackingCount { get; private set; }
        public int StuckCount { get; private set; }
        public int InRangeButNotAttackingCount { get; private set; }

        private void Start()
        {
            if (_spawnOnStart)
                Spawn();
        }

        [ContextMenu("Spawn")]
        public void Spawn()
        {
            Clear();
            _spawnTime = Time.time;
            _peakOverlapSeconds = 0f;

            if (_enemyPrefab == null)
            {
                Debug.LogError("EnemyCrowdProbe: 적 프리팹이 비어 있습니다.", this);
                return;
            }

            for (int i = 0; i < _count; i++)
            {
                Vector2 offset = Random.insideUnitCircle * _spawnRadius;
                Vector3 position = transform.position + new Vector3(offset.x, 0f, offset.y);

                if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                    position = hit.position;

                GameObject enemy = Instantiate(_enemyPrefab, position, Quaternion.identity, transform);
                enemy.name = $"{_enemyPrefab.name}_{i:00}";

                if (enemy.TryGetComponent(out EnemyChase chase))
                    chase.Initialize(_slotAllocator);

                _entries.Add(new Entry
                {
                    Transform = enemy.transform,
                    Agent = enemy.GetComponent<NavMeshAgent>(),
                    Brain = enemy.GetComponent<EnemyStateMachine>(),
                    Chase = enemy.GetComponent<EnemyChase>()
                });
            }
        }

        [ContextMenu("Clear")]
        public void Clear()
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Transform != null)
                    Destroy(entry.Transform.gameObject);
            }

            _entries.Clear();
        }

        private void MovePlayer()
        {
            if (_party == null)
                _party = FindFirstObjectByType<PartyManager>();

            IPartyMember member = _party != null ? _party.Current : null;

            if (member == null)
                return;

            Transform player = member.Transform;

            if (!_hasOrigin)
            {
                _playerOrigin = player.position;
                _hasOrigin = true;
            }

            // 좌우로 왕복. CharacterController가 있으면 Move로 옮긴다
            float x = Mathf.Sin(Time.time * Mathf.PI * 2f / _movePeriod) * _moveAmplitude;
            Vector3 wanted = _playerOrigin + new Vector3(x, 0f, 0f);
            Vector3 delta = wanted - player.position;
            delta.y = 0f;

            if (player.TryGetComponent(out CharacterController controller))
                controller.Move(delta);
            else
                player.position += delta;
        }

        private void Update()
        {
            if (_playerInvincible && _party != null && _party.Current != null)
                _party.Current.SetInvincible(true);

            if (_movePlayer)
                MovePlayer();

            Measure();

            if (Time.time < _nextLogTime)
                return;

            _nextLogTime = Time.time + _logInterval;
            Debug.Log($"[CrowdProbe] {_summary}");
        }

        private void Measure()
        {
            if (_party == null)
                _party = FindFirstObjectByType<PartyManager>();

            // 파티가 전멸하면 적에게 목표가 없어 모두 막힌 것으로 잡히므로 측정을 멈춘다
            if (_party != null && _party.IsDefeated)
            {
                _summary = "파티 전멸 - 측정 중단";
                return;
            }

            int alive = 0;
            int overlap = 0;
            int attacking = 0;
            int stuck = 0;
            int inRangeIdle = 0;
            int slotted = 0;
            int waiting = 0;
            int attackFromWait = 0;
            int standing = 0;
            int priorityMismatch = 0;
            int sectorMask = 0;
            Transform focus = _party != null && _party.Current != null ? _party.Current.Transform : null;
            int overlapLong = 0;

            foreach (Entry entry in _entries)
                entry.OverlappingNow = false;

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry a = _entries[i];

                if (a.Transform == null || !a.Transform.gameObject.activeInHierarchy || a.Brain == null || a.Brain.State == EnemyState.Dead)
                    continue;

                alive++;

                if (a.Brain.State == EnemyState.Attack)
                {
                    attacking++;

                    // 안쪽 슬롯이 아닌 적이 공격 중이면 공격 가능 판정이 샌 것이다
                    if (a.Chase != null && a.Chase.IsWaiting)
                        attackFromWait++;
                }

                if (a.Chase != null && a.Chase.SlotIndex >= 0)
                    slotted++;

                // 공격·경직·그로기 중이면 우선순위가 기본값보다 낮아야 하고, 그 밖이면 기본값이어야 한다
                if (a.Agent != null)
                {
                    bool isStanding = a.Brain.State is EnemyState.Attack or EnemyState.Staggered or EnemyState.Groggy;
                    bool raised = a.Agent.avoidancePriority < _expectedBasePriority;

                    if (isStanding)
                        standing++;

                    if (isStanding != raised)
                        priorityMismatch++;
                }

                // 대상 주위를 45도 구간 8개로 나눠 적이 몇 구간에 있는지 센다 (한 점에 몰리면 작다)
                if (focus != null)
                {
                    Vector3 around = a.Transform.position - focus.position;
                    float degrees = (Mathf.Atan2(around.x, around.z) * Mathf.Rad2Deg + 360f) % 360f;
                    sectorMask |= 1 << Mathf.Min(7, (int)(degrees / 45f));
                }

                // 에이전트 반경의 절반보다 가까우면 몸이 겹친 것으로 센다
                for (int j = i + 1; j < _entries.Count; j++)
                {
                    Entry b = _entries[j];

                    if (b.Transform == null || !b.Transform.gameObject.activeInHierarchy)
                        continue;

                    Vector3 delta = a.Transform.position - b.Transform.position;
                    delta.y = 0f;
                    float limit = (a.Agent != null ? a.Agent.radius : 0.5f);

                    if (delta.sqrMagnitude < limit * limit)
                    {
                        overlap++;
                        a.OverlappingNow = true;
                        b.OverlappingNow = true;
                    }
                }

                // 겹침이 이어진 시간. 오래 이어지면 서로 밀려나지 못하고 박힌 것이다
                a.OverlapTime = a.OverlappingNow ? a.OverlapTime + Time.deltaTime : 0f;

                // 스폰 직후에는 한 점에 겹쳐 있다가 풀리는 중이므로 처음 5초는 최대값에 넣지 않는다
                bool settled = Time.time - _spawnTime > 5f;

                if (settled)
                    _peakOverlapSeconds = Mathf.Max(_peakOverlapSeconds, a.OverlapTime);

                if (settled && a.OverlapTime >= _longOverlapSeconds)
                    overlapLong++;

                bool chasing = a.Brain.State == EnemyState.Chase;
                bool slow = a.Agent != null && a.Agent.velocity.sqrMagnitude < _stuckSpeed * _stuckSpeed;
                bool inRange = a.Chase != null && a.Chase.IsInAttackRange;

                a.StillTime = chasing && slow ? a.StillTime + Time.deltaTime : 0f;

                if (a.StillTime >= _stuckSeconds)
                {
                    if (inRange)
                        inRangeIdle++;
                    else if (a.Chase != null && a.Chase.IsWaiting)
                        waiting++;
                    else
                        stuck++;
                }
            }

            OverlapCount = overlap;
            AttackingCount = attacking;
            StuckCount = stuck;
            InRangeButNotAttackingCount = inRangeIdle;

            _summary = $"alive={alive} overlapPairs={overlap} attacking={attacking} stuckOutOfRange={stuck} idleInRange={inRangeIdle} slotted={slotted} waiting={waiting} attackFromWait={attackFromWait} standing={standing} prioMismatch={priorityMismatch} overlapLong={overlapLong} peakOverlap={_peakOverlapSeconds:F1}s sectors={CountBits(sectorMask)}/8";
        }

        private static int CountBits(int mask)
        {
            int count = 0;

            for (; mask != 0; mask &= mask - 1)
                count++;

            return count;
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(10f, 10f, 700f, 24f), $"CrowdProbe  {_summary}");
        }

        private void OnDrawGizmos()
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Transform == null || entry.Brain == null)
                    continue;

                Gizmos.color = entry.Brain.State switch
                {
                    EnemyState.Attack => Color.red,
                    EnemyState.Chase => entry.StillTime >= _stuckSeconds ? Color.magenta : Color.yellow,
                    _ => Color.gray
                };

                Gizmos.DrawWireSphere(entry.Transform.position + Vector3.up * 0.1f, entry.Agent != null ? entry.Agent.radius : 0.5f);
            }
        }
    }
}
