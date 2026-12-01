using System.Collections.Generic;
using UnityEngine;

// Pool for frequently spawned PlayerA projectiles and short-lived effects.
// Prefabs with custom lifetime or movement scripts keep their original instantiate/destroy behavior.
public class PlayerACombatPool : MonoBehaviour
{
    private const int MaxIdlePerPrefab = 32;
    private const int MaxWormholeEffects = 48;
    private static PlayerACombatPool s_instance;

    private sealed class Bucket
    {
        public bool Reusable;
        public readonly Stack<PlayerAPooledInstance> Idle = new Stack<PlayerAPooledInstance>();
    }

    private readonly Dictionary<GameObject, Bucket> _buckets = new Dictionary<GameObject, Bucket>();
    private readonly List<PlayerAPooledInstance> _active = new List<PlayerAPooledInstance>();
    private readonly HashSet<PlayerAPooledInstance> _wormholeEffects = new HashSet<PlayerAPooledInstance>();
    private Transform _storage;

    public static PlayerACombatPool Instance
    {
        get
        {
            if (s_instance == null)
                s_instance = new GameObject("[PlayerA Combat Pool]").AddComponent<PlayerACombatPool>();
            return s_instance;
        }
    }

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(gameObject);
            return;
        }

        s_instance = this;
        _storage = new GameObject("Idle").transform;
        _storage.SetParent(transform, false);
        _storage.gameObject.SetActive(false);
    }

    public PlayerAProjectile SpawnProjectile(PlayerAProjectile prefab, Vector3 position, Quaternion rotation)
    {
        PlayerAPooledInstance instance = Rent(prefab.gameObject, position, rotation, null);
        return instance.GetComponent<PlayerAProjectile>();
    }

    public GameObject SpawnEffect(GameObject prefab, Vector3 position, Quaternion rotation,
        Transform parent, float lifetime, bool wormhole = false)
    {
        if (prefab == null || (wormhole && _wormholeEffects.Count >= MaxWormholeEffects))
            return null;

        PlayerAPooledInstance instance = Rent(prefab, position, rotation, parent);
        instance.Remaining = lifetime > 0f ? lifetime : -1f;
        if (wormhole)
        {
            _wormholeEffects.Add(instance);
            instance.PlayAllParticles();
        }
        return instance.gameObject;
    }

    private PlayerAPooledInstance Rent(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        if (!_buckets.TryGetValue(prefab, out Bucket bucket))
        {
            bucket = new Bucket { Reusable = CanReuse(prefab) };
            _buckets.Add(prefab, bucket);
        }

        PlayerAPooledInstance instance = null;
        while (bucket.Idle.Count > 0 && instance == null)
            instance = bucket.Idle.Pop();

        if (instance == null)
        {
            // Keep unsupported prefabs on the original lifecycle path.
            GameObject created = bucket.Reusable
                ? Instantiate(prefab, _storage)
                : Instantiate(prefab, position, rotation, parent);
            instance = created.AddComponent<PlayerAPooledInstance>();
            instance.Initialize(this, prefab, bucket.Reusable);
        }

        instance.Begin(position, rotation, parent);
        _active.Add(instance);
        return instance;
    }

    private static bool CanReuse(GameObject prefab)
    {
        foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
        {
            if (component == null || component is Transform || component is Renderer
                || component is MeshFilter || component is ParticleSystem || component is TrailRenderer
                || component is Light || component is PlayerAProjectile
                || component is UnityEngine.Rendering.Universal.UniversalAdditionalLightData)
                continue;

            return false;
        }
        return true;
    }

    public void Release(PlayerAPooledInstance instance, float delay = 0f)
    {
        if (instance == null || instance.Owner != this || !instance.IsRented || instance.IsReturning)
            return;

        instance.IsReturning = true;
        if (delay > 0f)
            instance.Remaining = delay;
        else
            ReturnNow(instance);
    }

    private void Update()
    {
        Tick(Time.deltaTime);
    }

    // Use game time, matching Destroy(delay).
    public void Tick(float deltaTime)
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            PlayerAPooledInstance instance = _active[i];
            if (instance == null)
            {
                _wormholeEffects.Remove(instance);
                _active.RemoveAt(i);
                continue;
            }
            if (instance.Remaining < 0f)
                continue;

            instance.Remaining -= deltaTime;
            if (instance.Remaining <= 0f)
                ReturnNow(instance);
        }
    }

    private void ReturnNow(PlayerAPooledInstance instance)
    {
        _active.Remove(instance);
        _wormholeEffects.Remove(instance);
        instance.IsRented = false;
        if (!instance.Reusable || instance.Prefab == null)
        {
            DestroyObject(instance.gameObject);
            return;
        }

        instance.ResetForStorage(_storage);
        Bucket bucket = _buckets[instance.Prefab];
        if (bucket.Idle.Count < MaxIdlePerPrefab)
            bucket.Idle.Push(instance);
        else
            DestroyObject(instance.gameObject);
    }

    private void OnDestroy()
    {
        if (s_instance == this)
            s_instance = null;
        // Clean up active effects and detached trails with the scene.
        foreach (PlayerAPooledInstance instance in _active)
        {
            if (instance != null)
                DestroyObject(instance.gameObject);
        }
        _active.Clear();
        _wormholeEffects.Clear();
    }

    private static void DestroyObject(GameObject target)
    {
        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }
}
