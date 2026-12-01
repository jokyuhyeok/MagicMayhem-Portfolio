using UnityEngine;

// 한 번만 생기는(버스트) 입자를 수명 중간에서 붙잡아 계속 띄워 둔다. 결계 실드 이펙트(VFX_GeometricShield)의 정육면체·바닥 마법진을
// 멈춰 있는 오브젝트(속성 마력석 ElementStone)로 쓸 때 붙인다. 켜질 때 등장 연출이 재생된 뒤 그 모습에 머문다 (BossBarrierShield와 같은 방식)
public class HeldBurstParticles : MonoBehaviour
{
    // 붙잡아 둘 수명 위치(0~1). 등장이 끝나고 사라지기 전인 구간이어야 한다.
    // 결계 실드 이펙트는 0.12에서 가장 밝다: 정육면체·마법진이 다 드러난 직후이고(커스텀 데이터 Y 침식이 0.06~0.1에서 끝남), 그 뒤로는 밝기(X)가 조금씩 줄어든다
    [SerializeField, Range(0.05f, 0.9f)] private float _holdNormalizedAge = 0.12f;

    private ParticleSystem[] _systems;
    private ParticleSystem.Particle[] _buffer = new ParticleSystem.Particle[16];

    private void Awake()
    {
        _systems = GetComponentsInChildren<ParticleSystem>(true);
    }

    private void LateUpdate()
    {
        foreach (ParticleSystem ps in _systems)
            Hold(ps);
    }

    // 수명 위치가 붙잡을 위치를 넘은 입자를 그 위치로 되돌린다
    private void Hold(ParticleSystem ps)
    {
        int count = ps.particleCount;

        if (count == 0)
            return;

        if (_buffer.Length < count)
            _buffer = new ParticleSystem.Particle[count];

        count = ps.GetParticles(_buffer, count);
        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            float lifetime = _buffer[i].startLifetime;

            if (1f - _buffer[i].remainingLifetime / lifetime > _holdNormalizedAge)
            {
                _buffer[i].remainingLifetime = lifetime * (1f - _holdNormalizedAge);
                changed = true;
            }
        }

        if (changed)
            ps.SetParticles(_buffer, count);
    }
}
