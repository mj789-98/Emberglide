using System;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Receives the AnimationEvents baked into the sourced pack's clips.
    ///
    /// The clips call into components the pack ships and this project strips -- PlaySound was
    /// AnimatorEventSounds, Eyes was BlinkEyes. With the receivers gone Unity logs "has no
    /// receiver! Are you missing a component?" on every firing, which on a looping wingbeat is
    /// several errors a second and buries the console.
    ///
    /// Editing the clips to delete the events was the alternative and is worse: they are vendor
    /// assets shared by every dragon in the pack, so the edit is destructive AND undone by the
    /// next asset update.
    ///
    /// SIGNATURES ARE COPIED FROM THE PACK'S OWN RECEIVERS, NOT GUESSED. Unity resolves an
    /// animation event by method name and parameter type, so a near-miss still errors:
    ///
    ///     AnimatorEventSounds.PlaySound(AnimationEvent e)   <- not (string)
    ///     BlinkEyes.Eyes(int ID)                            <- int only, no overload
    ///
    /// The first attempt at this file used PlaySound(string) and gave Eyes both an int and a
    /// no-arg overload. The string form would not have matched at all, and the overload pair
    /// makes the method ambiguous to reflection -- which is how Unity finds it.
    ///
    /// FireAttack and EnterTag have no receiver anywhere in this pack version; their clips
    /// expect a script from another Malbers package. Nothing we currently play fires them, but
    /// they cost nothing to cover and would otherwise be the next console spam.
    ///
    /// These are not stubs to silence a warning. They are frame-accurate cues the animator
    /// hands over for free, and two are worth real money later:
    ///
    ///     PlaySound with "Wing Flap"  -- the exact frame of a wingbeat, for Phase 7 audio
    ///     FireAttack                  -- the frame flame should leave the mouth (GDD 5.2)
    ///
    /// So each is re-broadcast as a C# event rather than swallowed. Nothing subscribes yet; the
    /// point is that when Phase 7 arrives the timing is already there and already correct.
    ///
    /// Every method here must be PUBLIC and on the same GameObject as the Animator. That is how
    /// Unity resolves animation events.
    /// </summary>
    public sealed class DragonAnimationEvents : MonoBehaviour
    {
        /// <summary>Raised on a sound cue. Read <see cref="AnimationEvent.stringParameter"/> for the name.</summary>
        public event Action<AnimationEvent> SoundCue;

        /// <summary>Raised on the frame flame should be emitted (GDD 5.2).</summary>
        public event Action<int> FireCue;

        /// <summary>Raised on the pack's blink cue.</summary>
        public event Action<int> EyeCue;

        /// <summary>Raised on the pack's state-tag cue.</summary>
        public event Action<string> TagCue;

        // ---- AnimationEvent entry points. Names and signatures are fixed by the clips. ----

        public void PlaySound(AnimationEvent e)
        {
            SoundCue?.Invoke(e);
        }

        public void Eyes(int id)
        {
            EyeCue?.Invoke(id);
        }

        public void FireAttack(int phase)
        {
            FireCue?.Invoke(phase);
        }

        public void EnterTag(string tag)
        {
            TagCue?.Invoke(tag);
        }
    }
}
