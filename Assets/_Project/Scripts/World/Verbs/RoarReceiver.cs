using System.Collections.Generic;
using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// Base for anything that reacts to the roar (GDD 5.4).
    ///
    /// A base class rather than an interface because the registry is the point: the roar
    /// has to reach every responder inside a 180 m Ancient radius, and walking a static
    /// list beats an OverlapSphere that would return several hundred colliders — most of
    /// them terrain and trees that care nothing about being roared at.
    /// </summary>
    public abstract class RoarReceiver : MonoBehaviour
    {
        public static readonly List<RoarReceiver> Active = new();

        protected virtual void OnEnable()
        {
            Active.Add(this);
        }

        protected virtual void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>
        /// <paramref name="intensity"/> falls from 1 at the dragon to 0 at the edge of the
        /// stage's roar radius, so a responder can scale its reaction with how close the
        /// dragon actually was rather than treating every roar as maximum.
        /// </summary>
        public abstract void OnRoar(Vector3 origin, float intensity);
    }
}
