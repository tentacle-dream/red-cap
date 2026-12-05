using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace Unimator.Audio
{
    [CreateAssetMenu(menuName = "Unimator/Audio Timeline", fileName = "UnimatorAudioTimeline")]
    public sealed class UnimatorAudioTimelineAsset : ScriptableObject
    {
        public AnimationClip              animationClip;
        public AudioMixerGroup            defaultOutputGroup;
        public List<UnimatorAudioTrack>   tracks   = new ();
        public List<UnimatorAudioSegment> segments = new ();

        public UnimatorAudioTrack GetTrack(int trackIndex)
        {
            return trackIndex >= 0 && trackIndex < tracks.Count ? tracks[trackIndex] : null;
        }

        public bool IsValid(UnimatorAudioSegment segment)
        {
            return segment != null && segment.resource != null && segment.Duration > 0f;
        }

        public AudioMixerGroup ResolveOutputGroup(UnimatorAudioSegment segment)
        {
            UnimatorAudioTrack track = segment != null ? GetTrack(segment.trackIndex) : null;
            return track != null && track.outputGroup != null ? track.outputGroup : defaultOutputGroup;
        }

        public bool HasEffectiveSolo()
        {
            return (from segment in segments where IsValid(segment) && segment.solo select GetTrack(segment.trackIndex)).Any(track => track == null || !track.muted);
        }

        public bool IsAudible(UnimatorAudioSegment segment)
        {
            return IsAudible(segment, HasEffectiveSolo());
        }

        public bool IsAudible(UnimatorAudioSegment segment, bool hasEffectiveSolo)
        {
            if (!IsValid(segment)) return false;

            UnimatorAudioTrack track = GetTrack(segment.trackIndex);
            if (track != null && track.muted) return false;
            if (hasEffectiveSolo) return segment.solo;

            return !segment.muted;
        }

        public UnimatorAudioSegment FindSegment(string id)
        {
            return string.IsNullOrEmpty(id) ? null : segments.FirstOrDefault(segment => segment != null && segment.id == id);
        }
    }

    [Serializable]
    public sealed class UnimatorAudioTrack
    {
        public string          name = "Track";
        public bool            muted;
        public AudioMixerGroup outputGroup;
    }

    [Serializable]
    public sealed class UnimatorAudioSegment
    {
        public string        id = Guid.NewGuid().ToString("N");
        public AudioResource resource;      // ресурс: AudioClip или AudioRandomContainer
        public string        displayName;
        public int           trackIndex;
        public float         startTime;
        public float         sourceOffset;
        public float         duration;
        public float         volume = 1f;
        public bool          muted;
        public bool          solo;


        public AudioClip Clip
        {
            get { return resource as AudioClip; }
        }
        
        public bool IsRandomContainer => resource && !(resource is AudioClip);

        public float EndTime => startTime + Duration;

        public float Duration
        {
            get
            {
                if (duration > 0f) return duration;
                AudioClip backing = Clip;
                return backing ? Mathf.Max(0f, backing.length - Mathf.Max(0f, sourceOffset)) : 0f;
            }
        }

        public string Name
        {
            get
            {
                if (!string.IsNullOrEmpty(displayName)) return displayName;
                return resource ? resource.name : "Audio";
            }
        }
    }
}
