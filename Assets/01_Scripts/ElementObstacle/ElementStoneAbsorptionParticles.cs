using UnityEngine;

namespace ElementObstacle
{
    // 월드 공간의 각 입자가 현재 조작 캐릭터에게 모인다. 방출기 자체를 이동시키지 않는다.
    public class ElementStoneAbsorptionParticles : MonoBehaviour
    {
        private PartyManager _party;
        private ParticleSystem _system;
        private ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[64];
        private Vector3 _lastTarget;

        public void Begin(PartyManager party, ParticleSystem system, float duration)
        {
            _party = party;
            _system = system;
            _lastTarget = transform.position + Vector3.up;
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = false;
            main.startSpeed = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(duration * 0.85f, duration * 1.25f);
            var emission = system.emission;
            emission.enabled = false;
            var velocity = system.velocityOverLifetime;
            velocity.enabled = false;
            var noise = system.noise;
            noise.enabled = false;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.55f;
            shape.scale = Vector3.one;
            system.Play(true);
            system.Emit(48);
        }

        private void LateUpdate()
        {
            if (_system == null) return;
            var member = _party != null ? _party.Current : null;
            if (member != null && !member.IsDead) _lastTarget = member.Transform.position + Vector3.up;
            int count = _system.GetParticles(_particles);
            for (int i = 0; i < count; i++)
            {
                var p = _particles[i];
                // 조금 떠오른 뒤 가속하여, 수명이 끝나기 전에 캐릭터의 몸 중심으로 모인다.
                float age = 1f - p.remainingLifetime / p.startLifetime;
                float speed = Vector3.Distance(p.position, _lastTarget) / Mathf.Max(p.remainingLifetime - 0.12f, 0.04f);
                p.position = Vector3.MoveTowards(p.position, _lastTarget, speed * Time.deltaTime * Mathf.Lerp(0.3f, 1.6f, age));
                p.position += Vector3.up * (Mathf.Sin(age * Mathf.PI) * 0.3f * Time.deltaTime);
                p.velocity = Vector3.zero;
                if ((p.position - _lastTarget).sqrMagnitude < 0.04f) p.remainingLifetime = 0f;
                _particles[i] = p;
            }
            _system.SetParticles(_particles, count);
        }
    }
}
