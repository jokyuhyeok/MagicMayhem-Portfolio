using System;
using System.Collections;
using Enemy;
using Redcode.Pools;
using UnityEngine;

namespace Spawn.Wave
{
    // 몬스터 프리팹에 붙는 웨이브 연결 고리. 체력·이동·공격은 몬스터 쪽 컴포넌트가 맡음
    // 몬스터가 죽으면(EnemyHealth.OnDied) 웨이브에 바로 알리고, 사망 모션이 보이도록 잠시 뒤에 풀로 돌려보냄
    public class WaveMonster : MonoBehaviour
    {
        [SerializeField][Min(0f)] private float _returnDelay = 2f; // 죽은 뒤 풀로 돌아가기까지의 시간(초). 사망 모션 길이에 맞춤

        private Pool<WaveMonster> _owner;
        private EnemyHealth _health; // 없는 몬스터(테스트용)는 NotifyDied를 직접 불러야 함
        private bool _isDead;
        private bool _isReturned;

        public int Batch { get; private set; }
        public MonsterType Type { get; private set; }

        public event Action<WaveMonster> OnDied;
        public event Action<WaveMonster> OnReturning;

        private void Awake()
        {
            TryGetComponent(out _health);
        }

        private void OnEnable()
        {
            if (_health != null)
            {
                _health.OnDied += OnHealthDied;
            }
        }

        private void OnDisable()
        {
            OnReturning?.Invoke(this);
            if (_health != null)
            {
                _health.OnDied -= OnHealthDied;
            }
        }

        public void Setup(Pool<WaveMonster> owner, int batch, MonsterType type)
        {
            _owner = owner;
            Batch = batch;
            Type = type;
            _isDead = false;
            _isReturned = false;
        }

        // 웨이브 전에 미리 꺼내 둔 몬스터를 웨이브가 넘겨받을 때 그 웨이브 번호로 바꿈
        public void SetBatch(int batch)
        {
            Batch = batch;
        }

        // 웨이브에는 바로 알려 생존 수에서 빠지게 하고, 풀 반환만 늦춤
        public void NotifyDied()
        {
            if (_isDead || _isReturned)
            {
                return;
            }

            _isDead = true;
            OnDied?.Invoke(this);

            if (isActiveAndEnabled)
            {
                // 그 사이 웨이브가 끝나 먼저 반환되면 오브젝트가 꺼지면서 이 코루틴도 함께 멈춤
                StartCoroutine(ReturnAfterDelay());
            }
            else
            {
                ForceReturn();
            }
        }

        public void ForceReturn()
        {
            if (_isReturned)
            {
                return;
            }

            _isReturned = true;

            // 씬에 직접 배치한 몬스터는 풀에서 나오지 않아 돌아갈 풀이 없다. 쓰러진 자리에 그대로 둔다(사망 디졸브가 몸을 녹인다)
            if (_owner == null)
            {
                return;
            }

            _owner.Take(this);
        }

        private void OnHealthDied(EnemyHealth health)
        {
            NotifyDied();
        }

        private IEnumerator ReturnAfterDelay()
        {
            yield return new WaitForSeconds(_returnDelay);
            ForceReturn();
        }
    }
}
