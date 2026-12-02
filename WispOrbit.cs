using UnityEngine;

namespace BetterStaves;

internal sealed class WispOrbit : MonoBehaviour
{
    private GameObject _shield = null!;
    private Character? _character;
    private GameObject _orb = null!;
    private ParticleSystem _particles = null!;
    private TrailRenderer _trail = null!;
    private float _nextLookup;
    private float _warningTime;
    private bool _warningLogged;

    internal bool Ready => _orb != null && _orb.activeSelf;

    internal bool Initialize(GameObject shield, Character? character)
    {
        Material? material = EffectChanges.FindGlowMaterial();
        if (material == null)
            return false;

        _shield = shield;
        _character = character;
        _warningTime = Time.time + 10f;
        _orb = new GameObject("BetterStaves_WispOrb");
        _orb.transform.SetParent(transform, false);
        _particles = _orb.AddComponent<ParticleSystem>();
        _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = _particles.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = 0.25f;
        main.startSpeed = 0f;
        main.startSize = 0.22f;
        main.startColor = new Color(2f, 0.06f, 0.04f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 8;
        var emission = _particles.emission;
        emission.rateOverTime = 20f;
        var shape = _particles.shape;
        shape.enabled = false;
        _orb.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;

        _trail = _orb.AddComponent<TrailRenderer>();
        _trail.sharedMaterial = material;
        _trail.time = 0.25f;
        _trail.minVertexDistance = 0.02f;
        _trail.startWidth = 0.07f;
        _trail.endWidth = 0f;
        _trail.startColor = new Color(1f, 0.03f, 0.03f, 0.5f);
        _trail.endColor = new Color(1f, 0.03f, 0.03f, 0f);
        _orb.SetActive(false);
        return true;
    }

    internal void SetCharacter(Character character)
    {
        if (_character != character && _trail != null)
            _trail.Clear();
        _character = character;
    }

    private void Update()
    {
        if (_character == null && Time.time >= _nextLookup)
        {
            _nextLookup = Time.time + 1f;
            _character = EffectChanges.FindShieldCharacter(_shield);
        }
        CapsuleCollider? collider = _character != null ? _character.GetCollider() : null;
        if (collider == null || !collider.enabled)
        {
            if (_orb.activeSelf)
                _orb.SetActive(false);
            if (!_warningLogged && Time.time >= _warningTime)
            {
                BetterStavesPlugin.Log.LogWarning("Cannot find the protected character for the shield wisp.");
                _warningLogged = true;
            }
            return;
        }

        Bounds bounds = collider.bounds;
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.2f;
        float angle = Time.time * 1.1f;
        _orb.transform.position = bounds.center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        if (!_orb.activeSelf)
        {
            _orb.SetActive(true);
            _trail.Clear();
            _particles.Play();
        }
    }
}
