using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unimator.Audio;
using UnityEngine;
using UnityEngine.Audio;

namespace Unimator.Audio
{
public sealed class UnimatorAudioEventPlayer : MonoBehaviour
{
    private const double ScheduleLeadTime = 0.01d;

    public const string EventFunctionName = nameof(PlayUnimatorAudio);
    [SerializeField] private UnimatorAudioTimelineAsset       timeline;
    [SerializeField] private List<UnimatorAudioTimelineAsset> timelines = new ();
    [SerializeField] private List<UnimatorAudioSourceBinding> audioSourceBindings = new ();
    private readonly List<UnimatorAudioRuntimeVoice>          voices = new ();

    public UnimatorAudioTimelineAsset Timeline
    {
        get { return timeline; }
        set { RegisterTimeline(value); }
    }

    public List<UnimatorAudioSourceBinding> AudioSourceBindings
    {
        get
        {
            if (audioSourceBindings == null) audioSourceBindings = new List<UnimatorAudioSourceBinding>();
            return audioSourceBindings;
        }
    }

    public void RegisterTimeline(UnimatorAudioTimelineAsset value)
    {
        if (value == null) return;
        timeline = value;
        if (timelines == null) timelines = new List<UnimatorAudioTimelineAsset>();
        if (!timelines.Contains(value)) timelines.Add(value);
    }

    public void PlayUnimatorAudio(AnimationEvent animationEvent)
    {
        if (animationEvent == null) return;

        UnimatorAudioTimelineAsset eventTimeline = animationEvent.objectReferenceParameter as UnimatorAudioTimelineAsset;
        PlaySegment(eventTimeline != null ? eventTimeline : ResolveTimeline(animationEvent.animatorClipInfo.clip), animationEvent.stringParameter);
    }

    public void PlaySegment(string segmentId) => PlaySegment(timeline, segmentId);

    public UnimatorAudioTimelineAsset ResolveTimeline(AnimationClip clip)
    {
        if (clip == null || timeline != null && timeline.animationClip == clip || timelines == null) return timeline;

        foreach (var candidate in timelines.Where(candidate => candidate != null && candidate.animationClip == clip))
        {
            return candidate;
        }

        return timeline;
    }

    private void PlaySegment(UnimatorAudioTimelineAsset activeTimeline, string segmentId)
    {
        if (activeTimeline == null) return;

        UnimatorAudioSegment segment = activeTimeline.FindSegment(segmentId);
        if (!activeTimeline.IsAudible(segment)) return;

        double startDsp = AudioSettings.dspTime + ScheduleLeadTime;
        double endDsp = startDsp + segment.Duration;
        UnimatorAudioSourceBinding binding = ResolveBinding(segment.trackIndex);
        AudioSource template = binding != null ? binding.template : null;
        UnimatorAudioRuntimeVoice voice = AcquireVoice(startDsp, endDsp, template);
        AudioSource source = voice.Source;

        ApplyBindingSettings(source, binding);
        source.resource = segment.resource;
        source.outputAudioMixerGroup = activeTimeline.ResolveOutputGroup(segment);
        source.volume = Mathf.Clamp01(GetBindingVolume(binding) * segment.volume);
        source.loop = false;

        AudioClip clip = segment.Clip;
        if (clip != null) source.time = Mathf.Clamp(segment.sourceOffset, 0f, Mathf.Max(0f, clip.length - 0.001f));

        source.PlayScheduled(startDsp);
        source.SetScheduledEndTime(endDsp);
        StartCoroutine(StopAtDspTime(voice, voice.Generation, endDsp));
    }

    public AudioSource ResolveTemplate(int trackIndex)
    {
        UnimatorAudioSourceBinding binding = ResolveBinding(trackIndex);
        return binding != null ? binding.template : null;
    }

    public UnimatorAudioSourceBinding ResolveBinding(int trackIndex)
    {
        UnimatorAudioSourceBinding allTracks = null;
        List<UnimatorAudioSourceBinding> bindings = AudioSourceBindings;
        foreach (var binding in bindings.Where(binding => binding != null))
        {
            if (binding.trackIndex == trackIndex) return binding;
            if (binding.trackIndex == UnimatorAudioSourceBinding.AllTracks && allTracks == null) allTracks = binding;
        }
        return allTracks;
    }

    public static float GetBindingVolume(UnimatorAudioSourceBinding binding)
    {
        if (binding == null) return 1f;
        return binding.template != null ? binding.template.volume : binding.volume;
    }

    public static void ApplyBindingSettings(AudioSource target, UnimatorAudioSourceBinding binding)
    {
        if (binding == null || binding.template != null)
        {
            ApplyTemplateSettings(target, binding != null ? binding.template : null);
            return;
        }

        ResetConfigurableSettings(target);
        target.priority              = binding.priority;
        target.pitch                 = binding.pitch;
        target.panStereo             = binding.panStereo;
        target.spatialBlend          = binding.spatialBlend;
        target.reverbZoneMix         = binding.reverbZoneMix;
        target.spatialize            = binding.spatialize;
        target.spatializePostEffects = binding.spatializePostEffects;
        target.dopplerLevel          = binding.dopplerLevel;
        target.spread                = binding.spread;
        target.rolloffMode           = binding.rolloffMode;
        target.minDistance           = binding.minDistance;
        target.maxDistance           = binding.maxDistance;
        target.bypassEffects         = binding.bypassEffects;
        target.bypassListenerEffects = binding.bypassListenerEffects;
        target.bypassReverbZones     = binding.bypassReverbZones;
    }

    private UnimatorAudioRuntimeVoice AcquireVoice(double dspNow, double occupiedUntilDsp, AudioSource template)
    {
        GameObject host = template != null ? template.gameObject : gameObject;
        foreach (var voice in voices.Where(voice => voice.Source != null && voice.Source.gameObject == host && voice.IsAvailable(dspNow)))
        {
            voice.BeginUse(occupiedUntilDsp);
            return voice;
        }

        AudioSource source = host.AddComponent<AudioSource>();
        UnimatorAudioRuntimeVoice created = new UnimatorAudioRuntimeVoice(source);
        voices.Add(created);
        created.BeginUse(occupiedUntilDsp);
        return created;
    }

    public static void ApplyTemplateSettings(AudioSource target, AudioSource template)
    {
        if (target == null)  return;
        ResetConfigurableSettings(target);
        if (template == null) return;

        target.priority              = template.priority;
        target.pitch                 = template.pitch;
        target.panStereo             = template.panStereo;
        target.spatialBlend          = template.spatialBlend;
        target.reverbZoneMix         = template.reverbZoneMix;
        target.bypassEffects         = template.bypassEffects;
        target.bypassListenerEffects = template.bypassListenerEffects;
        target.bypassReverbZones     = template.bypassReverbZones;
        target.dopplerLevel          = template.dopplerLevel;
        target.spread                = template.spread;
        target.rolloffMode           = template.rolloffMode;
        target.minDistance           = template.minDistance;
        target.maxDistance           = template.maxDistance;
        target.ignoreListenerPause   = template.ignoreListenerPause;
        target.ignoreListenerVolume  = template.ignoreListenerVolume;
        target.velocityUpdateMode    = template.velocityUpdateMode;
        target.spatialize            = template.spatialize;
        target.spatializePostEffects = template.spatializePostEffects;

        CopyCurve(template, target, AudioSourceCurveType.CustomRolloff);
        CopyCurve(template, target, AudioSourceCurveType.SpatialBlend);
        CopyCurve(template, target, AudioSourceCurveType.ReverbZoneMix);
        CopyCurve(template, target, AudioSourceCurveType.Spread);
    }

    private static void ResetConfigurableSettings(AudioSource source)
    {
        source.outputAudioMixerGroup = null;
        source.volume = 1f;
        source.pitch = 1f;
        source.panStereo = 0f;
        source.spatialBlend = 0f;
        source.reverbZoneMix = 1f;
        source.priority = 128;
        source.bypassEffects = false;
        source.bypassListenerEffects = false;
        source.bypassReverbZones = false;
        source.dopplerLevel = 1f;
        source.spread = 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 1f;
        source.maxDistance = 500f;
        source.ignoreListenerPause = false;
        source.ignoreListenerVolume = false;
        source.velocityUpdateMode = AudioVelocityUpdateMode.Auto;
        source.spatialize = false;
        source.spatializePostEffects = false;
        source.loop = false;
        source.playOnAwake = false;
    }

    private static void CopyCurve(AudioSource source, AudioSource target, AudioSourceCurveType curveType)
    {
        AnimationCurve curve = source.GetCustomCurve(curveType);
        if (curve == null) return;

        AnimationCurve copy = new AnimationCurve(curve.keys)
        {
            preWrapMode  = curve.preWrapMode,
            postWrapMode = curve.postWrapMode
        };
        target.SetCustomCurve(curveType, copy);
    }

    private static IEnumerator StopAtDspTime(UnimatorAudioRuntimeVoice voice, uint generation, double endDsp)
    {
        while (AudioSettings.dspTime < endDsp)
        {
            if (!voice.MatchesGeneration(generation)) yield break;
            yield return null;
        }

        if (voice.MatchesGeneration(generation) && voice.Source != null) voice.Source.Stop();
    }
}

[System.Serializable]
public sealed class UnimatorAudioSourceBinding
{
    public const int               AllTracks = -1;
    public int                     trackIndex = AllTracks;
    public AudioSource             template;
    [Range(0f, 1f)]   public float volume = 1f;
    [Range(-3f, 3f)]  public float pitch  = 1f;
    [Range(0, 256)]   public int   priority = 128;
    [Range(-1f, 1f)]  public float panStereo;
    [Range(0f, 1f)]   public float spatialBlend;
    [Range(0f, 1.1f)] public float reverbZoneMix = 1f;
    public bool                    spatialize;
    public bool                    spatializePostEffects;
    [Range(0f, 5f)]   public float dopplerLevel = 1f;
    [Range(0f, 360f)] public float spread;
    public AudioRolloffMode        rolloffMode = AudioRolloffMode.Logarithmic;
    public float                   minDistance = 1f;
    public float                   maxDistance = 500f;
    public bool                    bypassEffects;
    public bool                    bypassListenerEffects;
    public bool                    bypassReverbZones;
}

public sealed class UnimatorAudioRuntimeVoice
{
    public AudioSource Source { get; }
    public uint        Generation { get; private set; }
    public double      OccupiedUntilDsp { get; private set; }

    public UnimatorAudioRuntimeVoice(AudioSource source) => Source = source;

    public bool IsAvailable(double dspNow)
    {
        return Source != null && dspNow >= OccupiedUntilDsp;
    }

    public bool MatchesGeneration(uint generation)
    {
        return Generation == generation;
    }

    public void BeginUse(double occupiedUntilDsp)
    {
        ResetSource();
        Generation++;
        OccupiedUntilDsp = occupiedUntilDsp;
    }

    private void ResetSource()
    {
        if (Source == null) return;

        Source.Stop();
        if (Source.resource is AudioClip) Source.time = 0f;
        Source.resource = null;
        UnimatorAudioEventPlayer.ApplyTemplateSettings(Source, null);
    }
}
}
