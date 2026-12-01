using System;
using System.Collections.Generic;
using ElementObstacle;
using Enemy;
using UnityEngine;

namespace Spawn.Wave
{
    public class MonsterSpawnEffect : MonoBehaviour
    {
        [Serializable]
        public class Rule
        {
            public WaveMonster Prefab;
            public DamageElement Element;
            public bool Persistent;
        }

        [Header("속성 효과 프리팹")]
        [SerializeField] private GameObject _fireEffect;
        [SerializeField] private GameObject _lightningEffect;
        [Tooltip("지정한 프리팹만 연출 적용. Persistent는 사망/풀 반환 전까지 유지한다.")]
        [SerializeField] private Rule[] _rules = Array.Empty<Rule>();
        [Header("일반 몬스터 생성 연출 (초)")]
        [SerializeField] private bool _normalSpawnEnabled = true;
        [SerializeField, Min(0f)] private float _holdDuration = 0.75f;
        [SerializeField, Min(0f)] private float _fadeIn = 0.1f;
        [SerializeField, Min(0f)] private float _fadeOut = 0.15f;

        [Header("일반 스테이지 등장 연출")]
        [Tooltip("플레이어가 다가오기 전까지 두르는 일렁이는 투명 효과 (Mesh Effect)")]
        [SerializeField] private GameObject _hiddenEffect;
        [Tooltip("아래에서 위로 올라오는 디졸브 셰이더 (SG_ToonDissolveRise)")]
        [SerializeField] private Shader _revealShader;
        [SerializeField, ColorUsage(false, true)] private Color _fireRevealColor = new(4f, 0.6f, 0.08f, 1f);
        [SerializeField, ColorUsage(false, true)] private Color _lightningRevealColor = new(0.2f, 0.55f, 4f, 1f);
        [SerializeField, Min(0.05f)] private float _revealDuration = 1.2f;

        private sealed class Playing
        {
            public ElementMeshEffect Effect;
            public bool Persistent;
            public float Age;
        }

        private readonly Dictionary<WaveMonster, Playing> _playing = new();
        private readonly List<WaveMonster> _finished = new();

        public void Play(WaveMonster monster, WaveMonster prefab)
        {
            Stop(monster);
            foreach (Rule rule in _rules)
            {
                if (rule.Prefab != prefab || (!rule.Persistent && !_normalSpawnEnabled)) continue;
                GameObject effect = rule.Element == DamageElement.Fire ? _fireEffect :
                    rule.Element == DamageElement.Lightning ? _lightningEffect : null;
                if (!effect) return;
                var playing = new Playing
                {
                    Effect = new ElementMeshEffect(monster.GetComponentsInChildren<Renderer>(), effect),
                    Persistent = rule.Persistent
                };
                _playing.Add(monster, playing);
                monster.OnDied += Stop;
                monster.OnReturning += Stop;
                playing.Effect.SetOpacity(rule.Persistent || _fadeIn <= 0f ? 1f : 0f);
                return;
            }
        }

        // 일반 스테이지용: 투명 효과를 두른 채 기다리게 한다. revealNow면 바로 속성 색 디졸브로 드러나고(웨이브 중 추가 스폰),
        // 아니면 웨이브가 시작될 때 WavePoint가 EnemySpawnReveal.Reveal을 부를 때까지 기다린다(웨이브 전 미리 배치).
        // 규칙에 없는 몬스터는 기존 생성 연출(Play)로 대신한다
        public void PlayHidden(WaveMonster monster, WaveMonster prefab, bool revealNow)
        {
            Rule rule = Array.Find(_rules, r => r.Prefab == prefab);
            if (rule == null || _hiddenEffect == null || _revealShader == null)
            {
                Play(monster, prefab);
                return;
            }

            Stop(monster);
            if (!monster.TryGetComponent(out EnemySpawnReveal reveal))
                reveal = monster.gameObject.AddComponent<EnemySpawnReveal>();

            Color color = rule.Element == DamageElement.Fire ? _fireRevealColor : _lightningRevealColor;
            reveal.Begin(_hiddenEffect, _revealShader, color, _revealDuration);
            if (revealNow)
                reveal.Reveal();
        }

        private void Update()
        {
            _finished.Clear();
            foreach (var pair in _playing)
            {
                WaveMonster monster = pair.Key;
                Playing playing = pair.Value;
                if (!monster || !monster.isActiveAndEnabled)
                {
                    _finished.Add(monster);
                    continue;
                }
                if (playing.Persistent) continue;
                playing.Age += Time.deltaTime;
                float end = _fadeIn + _holdDuration;
                if (playing.Age >= end + _fadeOut)
                {
                    _finished.Add(monster);
                    continue;
                }
                float opacity = playing.Age < _fadeIn ? playing.Age / _fadeIn :
                    playing.Age <= end || _fadeOut <= 0f ? 1f : 1f - (playing.Age - end) / _fadeOut;
                playing.Effect.SetOpacity(opacity);
            }
            foreach (WaveMonster monster in _finished) Stop(monster);
        }

        private void Stop(WaveMonster monster)
        {
            if (!_playing.Remove(monster, out Playing playing)) return;
            if (monster)
            {
                monster.OnDied -= Stop;
                monster.OnReturning -= Stop;
            }
            playing.Effect.Dispose();
        }

        private void OnDisable()
        {
            _finished.Clear();
            _finished.AddRange(_playing.Keys);
            foreach (WaveMonster monster in _finished) Stop(monster);
        }
    }
}
