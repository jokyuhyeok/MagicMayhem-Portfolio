using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// <see cref="EliteMeleeLaser"/>의 레이저를 그린다. 레이저가 켜져 있는 동안 레이저마다 이펙트를 시작점에 두고 끝점까지 선을 잇는다.
    /// 판정과 피해는 하지 않는다. 레이저 방향이 정해진 뒤에 그리도록 기본 실행 순서보다 늦게 돈다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class EliteMeleeLaserVfx : MonoBehaviour
    {
        private static readonly int s_mainTexStId = Shader.PropertyToID("_MainTex_ST");

        // 레이저 한 줄의 이펙트. EliteMeleeLaser의 레이저와 같은 순서로 넣는다
        [Serializable]
        private class BeamVisual
        {
            // 레이저 이펙트의 루트. 켜고 끄며, 시작점에 두고 레이저 방향을 보게 한다
            public Transform Root;
            public LineRenderer Line;
            public LineRenderer Core;
            // 레이저 끝 지점에 두는 이펙트
            public Transform Impact;
        }

        [SerializeField] private EliteMeleeLaser _laser;
        [SerializeField] private BeamVisual[] _beams;
        [SerializeField, Min(0.01f)] private float _lineTileLength = 20f;

        private MaterialPropertyBlock _lineProperties;
        private bool _isShowing;

        private void Awake()
        {
            if (_laser == null)
                _laser = GetComponentInParent<EliteMeleeLaser>();
        }

        private void OnEnable()
        {
            SetActive(false);
        }

        private void OnDisable()
        {
            SetActive(false);
        }

        private void LateUpdate()
        {
            if (_laser.IsFiring != _isShowing)
                SetActive(_laser.IsFiring);

            if (!_isShowing)
                return;

            for (int i = 0; i < _beams.Length && i < _laser.BeamCount; i++)
                UpdateBeam(_beams[i], _laser.GetOrigin(i), _laser.GetDirection(i), _laser.GetEndPoint(i));
        }

        private void UpdateBeam(BeamVisual beam, Vector3 origin, Vector3 direction, Vector3 end)
        {
            beam.Root.SetPositionAndRotation(origin, Quaternion.LookRotation(direction, Vector3.up));

            if (beam.Impact != null)
                beam.Impact.position = end;

            if (beam.Core != null)
            {
                beam.Core.SetPosition(0, origin);
                beam.Core.SetPosition(1, end);
            }

            if (beam.Line == null)
                return;

            beam.Line.SetPosition(0, origin);
            beam.Line.SetPosition(1, end);

            _lineProperties ??= new MaterialPropertyBlock();
            beam.Line.GetPropertyBlock(_lineProperties);
            _lineProperties.SetVector(s_mainTexStId, new Vector4(Vector3.Distance(origin, end) / _lineTileLength, 1f, 0f, 0f));
            beam.Line.SetPropertyBlock(_lineProperties);
        }

        private void SetActive(bool active)
        {
            _isShowing = active;

            if (_beams == null)
                return;

            foreach (BeamVisual beam in _beams)
            {
                if (beam.Root == null)
                    continue;

                beam.Root.gameObject.SetActive(active);

                if (!active)
                    continue;

                // 레이저 이펙트의 파티클은 자동 재생하지 않으므로 켤 때 직접 재생한다
                foreach (ParticleSystem system in beam.Root.GetComponentsInChildren<ParticleSystem>(true))
                    system.Play(false);
            }
        }
    }
}
