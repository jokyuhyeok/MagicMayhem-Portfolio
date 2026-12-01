using UnityEngine;

// Stores the original transform and particle state of one reusable instance.
public class PlayerAPooledInstance : MonoBehaviour
{
    public PlayerACombatPool Owner { get; private set; }
    public GameObject Prefab { get; private set; }
    public bool Reusable { get; private set; }
    public bool IsRented { get; set; }
    public bool IsReturning { get; set; }
    public float Remaining { get; set; }

    private Transform[] _transforms;
    private Transform[] _parents;
    private Vector3[] _positions;
    private Quaternion[] _rotations;
    private Vector3[] _scales;
    private bool[] _active;
    private ParticleSystem[] _particles;
    private TrailRenderer[] _trails;
    private bool[] _trailEmitting;
    private bool[] _playOnAwake;
    private PlayerAProjectile _projectile;

    public void Initialize(PlayerACombatPool owner, GameObject prefab, bool reusable)
    {
        Owner = owner;
        Prefab = prefab;
        Reusable = reusable;
        _projectile = GetComponent<PlayerAProjectile>();
        _particles = GetComponentsInChildren<ParticleSystem>(true);
        if (!reusable)
            return;

        _transforms = GetComponentsInChildren<Transform>(true);
        _parents = new Transform[_transforms.Length];
        _positions = new Vector3[_transforms.Length];
        _rotations = new Quaternion[_transforms.Length];
        _scales = new Vector3[_transforms.Length];
        _active = new bool[_transforms.Length];
        for (int i = 0; i < _transforms.Length; i++)
        {
            Transform child = _transforms[i];
            _parents[i] = child.parent;
            _positions[i] = child.localPosition;
            _rotations[i] = child.localRotation;
            _scales[i] = child.localScale;
            _active[i] = child.gameObject.activeSelf;
        }
        _playOnAwake = new bool[_particles.Length];
        for (int i = 0; i < _particles.Length; i++)
        {
            ParticleSystem.MainModule main = _particles[i].main;
            _playOnAwake[i] = main.playOnAwake;
            main.stopAction = ParticleSystemStopAction.None;
        }
        _trails = GetComponentsInChildren<TrailRenderer>(true);
        _trailEmitting = new bool[_trails.Length];
        for (int i = 0; i < _trails.Length; i++)
        {
            _trailEmitting[i] = _trails[i].emitting;
            _trails[i].autodestruct = false;
        }
    }

    public void Begin(Vector3 position, Quaternion rotation, Transform parent)
    {
        IsRented = true;
        IsReturning = false;
        Remaining = -1f;
        if (!Reusable)
            return;

        gameObject.SetActive(false);
        RestoreChildren();
        transform.SetParent(parent, false);
        transform.localScale = _scales[0];
        transform.SetPositionAndRotation(position, rotation);
        for (int i = 0; i < _trails.Length; i++)
        {
            _trails[i].Clear();
            _trails[i].emitting = _trailEmitting[i];
        }
        gameObject.SetActive(true);
        for (int i = 0; i < _particles.Length; i++)
        {
            if (_playOnAwake[i] && _particles[i].gameObject.activeInHierarchy)
                _particles[i].Play(false);
        }
    }

    public void PlayAllParticles()
    {
        foreach (ParticleSystem particles in _particles)
        {
            if (particles != null && particles.gameObject.activeInHierarchy)
                particles.Play(false);
        }
    }

    private void RestoreChildren()
    {
        for (int i = 1; i < _transforms.Length; i++)
        {
            Transform child = _transforms[i];
            if (child == null)
                continue;
            child.SetParent(_parents[i], false);
            child.localPosition = _positions[i];
            child.localRotation = _rotations[i];
            child.localScale = _scales[i];
            child.gameObject.SetActive(_active[i]);
        }
    }

    public void ResetForStorage(Transform storage)
    {
        gameObject.SetActive(false);
        RestoreChildren();
        foreach (ParticleSystem particles in _particles)
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        foreach (TrailRenderer trail in _trails)
            trail.Clear();
        if (_projectile != null)
            _projectile.ResetForPool();
        transform.SetParent(storage, false);
    }
}
