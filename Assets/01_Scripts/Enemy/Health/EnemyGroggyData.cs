using UnityEngine;

namespace Enemy
{
    // 엘리트·보스의 그로기 축적 수치. 엘리트용·보스용 에셋을 따로 만들어 쓴다.
    [CreateAssetMenu(fileName = "EnemyGroggyData", menuName = "Enemy/Groggy Data")]
    public class EnemyGroggyData : ScriptableObject
    {
        [SerializeField, Min(1f)] private float _maxGroggy = 100f;
        [Tooltip("속성 폭발이 아닌 일반 명중 한 번이 쌓는 양")]
        [SerializeField, Min(0f)] private float _hitAmount = 2f;
        [Tooltip("이 적의 공격을 패링당할 때 쌓는 양")]
        [SerializeField, Min(0f)] private float _parryAmount = 25f;
        [Tooltip("속성 폭발을 일으킨 명중을 맞았을 때 쌓는 양 (이 경우 일반 명중 양은 쌓지 않는다)")]
        [SerializeField, Min(0f)] private float _directBurstAmount = 20f;
        [Tooltip("속성 폭발 범위 안의 주변 적으로 맞았을 때 쌓는 양")]
        [SerializeField, Min(0f)] private float _splashBurstAmount = 10f;
        [SerializeField, Min(0f)] private float _groggyDuration = 5f;
        [SerializeField, Min(0f)] private float _attackDelayAfterGroggy = 1f;
        [SerializeField, Min(1f)] private float _damageTakenMultiplier = 1.5f;
        [SerializeField, Min(0f)] private float _regainLockDuration = 3f;

        public float MaxGroggy => _maxGroggy;
        public float HitAmount => _hitAmount;
        public float ParryAmount => _parryAmount;
        public float DirectBurstAmount => _directBurstAmount;
        public float SplashBurstAmount => _splashBurstAmount;
        // 그로기에 머무는 시간(초). 이 시간 동안 그로기 게이지도 0까지 줄어든다
        public float GroggyDuration => _groggyDuration;
        // 그로기가 끝나 추적으로 돌아간 뒤 공격을 다시 시작하기까지 기다리는 시간(초)
        public float AttackDelayAfterGroggy => _attackDelayAfterGroggy;
        // 그로기(무방비) 중 받는 피해에 곱하는 배율
        public float DamageTakenMultiplier => _damageTakenMultiplier;
        // 그로기가 끝난 뒤 그로기 축적을 무시하는 시간(초). 0이면 제한이 없다
        public float RegainLockDuration => _regainLockDuration;
    }
}
