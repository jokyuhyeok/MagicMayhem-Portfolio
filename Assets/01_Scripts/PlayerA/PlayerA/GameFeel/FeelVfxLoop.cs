using UnityEngine;

// VFX 프리팹의 파티클을 일정 시간 반복 재생하다가 새 입자만 멈추게 하는 작은 도우미 (FeelVfx.LoopSeconds).
// 게임 시간(Time.deltaTime)으로 흐른다. 컷신 영상이 게임을 멈춰 두는 동안은 같이 멈추고, 영상이 끝난 뒤부터 센다.
public sealed class FeelVfxLoop : MonoBehaviour
{
    private ParticleSystem[] _particles;
    private float _remaining;

    public static void Begin(GameObject instance, float seconds)
    {
        FeelVfxLoop loop = instance.AddComponent<FeelVfxLoop>();
        loop._particles = instance.GetComponentsInChildren<ParticleSystem>(true);
        loop._remaining = seconds;

        foreach (ParticleSystem particles in loop._particles)
        {
            ParticleSystem.MainModule main = particles.main;
            main.loop = true;
        }
    }

    private void Update()
    {
        _remaining -= Time.deltaTime;

        if (_remaining > 0f)
            return;

        foreach (ParticleSystem particles in _particles)
        {
            if (particles != null)
                particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        enabled = false;
    }
}
