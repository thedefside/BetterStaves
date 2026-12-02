using System.Collections.Generic;
using UnityEngine;

namespace BetterStaves;

internal sealed class BodyGlow : MonoBehaviour
{
    private readonly Dictionary<Renderer, GameObject> _auras = new();
    private GameObject _shield = null!;
    private Character? _character;
    private Material? _material;
    private float _nextRefresh;
    private float _warningTime;
    private bool _missingCharacterLogged;
    private bool _missingRendererLogged;

    internal bool HasAuras => _auras.Count > 0;

    internal bool Initialize(GameObject shield, Character? character)
    {
        _shield = shield;
        _character = character;
        _warningTime = Time.time + 10f;

        _material = EffectChanges.FindGlowMaterial();
        return _material != null;
    }

    internal void SetCharacter(Character character)
    {
        if (_character != character)
            ClearAuras();
        _character = character;
    }

    private void Update()
    {
        if (Time.time < _nextRefresh)
            return;
        _nextRefresh = Time.time + 1f;
        if (_character == null)
            _character = EffectChanges.FindShieldCharacter(_shield);
        if (_character == null)
        {
            if (!_missingCharacterLogged && Time.time >= _warningTime)
            {
                BetterStavesPlugin.Log.LogWarning("Cannot find the protected character for the shield body glow.");
                _missingCharacterLogged = true;
            }
            return;
        }

        bool foundSkinnedMesh = false;
        foreach (SkinnedMeshRenderer renderer in _character.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (renderer.enabled && renderer.sharedMesh != null && !renderer.transform.IsChildOf(_shield.transform) &&
                renderer.gameObject.activeInHierarchy)
            {
                foundSkinnedMesh = true;
                if (!_auras.ContainsKey(renderer))
                    AddAura(renderer);
            }
        }
        if (!foundSkinnedMesh)
        {
            foreach (MeshRenderer renderer in _character.GetComponentsInChildren<MeshRenderer>())
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (renderer.enabled && renderer.gameObject.activeInHierarchy && filter != null && filter.sharedMesh != null &&
                    !renderer.transform.IsChildOf(_shield.transform) && !_auras.ContainsKey(renderer))
                    AddAura(renderer);
            }
        }

        var removed = new List<Renderer>();
        foreach (var pair in _auras)
        {
            if (pair.Key == null || !pair.Key.enabled || !pair.Key.gameObject.activeInHierarchy ||
                !pair.Key.transform.IsChildOf(_character.transform) ||
                (foundSkinnedMesh && pair.Key is MeshRenderer))
            {
                if (pair.Value != null)
                {
                    pair.Value.SetActive(false);
                    Destroy(pair.Value);
                }
                removed.Add(pair.Key!);
            }
        }
        foreach (Renderer renderer in removed)
            _auras.Remove(renderer);
        if (_auras.Count == 0 && !_missingRendererLogged && Time.time >= _warningTime)
        {
            BetterStavesPlugin.Log.LogWarning($"Cannot create protection body glow: no visible body mesh on {_character.name}.");
            _missingRendererLogged = true;
        }
    }

    private void AddAura(Renderer renderer)
    {
        var aura = new GameObject("BetterStaves_BodyAura");
        aura.transform.SetParent(renderer.transform, false);
        var particles = aura.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = 1.5f;
        main.startSpeed = 0f;
        main.startSize = 0.28f;
        main.startColor = new Color(1f, 0.03f, 0.03f, 0.23f);
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 160;
        var emission = particles.emission;
        emission.rateOverTime = 90f;
        var shape = particles.shape;
        if (renderer is SkinnedMeshRenderer skinned)
        {
            shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
            shape.skinnedMeshRenderer = skinned;
        }
        else if (renderer is MeshRenderer mesh)
        {
            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
            shape.meshRenderer = mesh;
        }
        shape.useMeshColors = false;
        aura.GetComponent<ParticleSystemRenderer>().sharedMaterial = _material;
        particles.Play();
        _auras.Add(renderer, aura);
    }

    private void OnDisable() => ClearAuras();

    private void ClearAuras()
    {
        foreach (GameObject aura in _auras.Values)
        {
            if (aura == null)
                continue;
            aura.SetActive(false);
            Destroy(aura);
        }
        _auras.Clear();
    }
}
