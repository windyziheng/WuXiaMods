// CloseGate.cs - one-shot "close the result panel" gate.
//
// One instance per driver: two mini-games can be alive at the same time (e.g. the
// treasure box left open while the player enters fishing), so a shared static gate
// would let them keep resetting each other's state and re-fire forever.
//
// Rules:
//   * the delay belongs to one mini-game instance; a different instance starts over
//   * the panel disappearing (player closed it, or a new round) cancels the delay
//   * after the panel has been dismissed for an instance, IsDone() stays true so the
//     driver stops touching that UI entirely (no more keys, no more auto-start)
//   * Reset() is only for "the UI object is gone"
using System;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public class CloseGate
    {
        object boundLayer;
        object doneLayer;
        float due = -1f;
        bool fired;

        public bool Pending { get { return due >= 0f; } }

        // true once this exact mini-game instance has had its result dismissed
        public bool IsDone(object layer)
        {
            return layer != null && ReferenceEquals(doneLayer, layer);
        }

        // Call once per tick while the result panel is up. Returns true exactly once
        // per instance, when the close delay has elapsed.
        public bool Tick(object layer, bool ended)
        {
            if (layer == null) { Reset(); return false; }
            if (ReferenceEquals(doneLayer, layer)) return false;

            if (!ReferenceEquals(boundLayer, layer))
            {
                if (boundLayer != null) Log.Line("close gate: instance changed " + Id(boundLayer) + " -> " + Id(layer));
                boundLayer = layer;
                due = -1f;
                fired = false;
            }

            if (!ended) { Cancel(); return false; }
            if (fired) return false;

            if (due < 0f)
            {
                due = Time.realtimeSinceStartup + MiniGameUtil.CloseDelay;
                return false;
            }
            if (Time.realtimeSinceStartup < due) return false;

            fired = true;
            due = -1f;
            doneLayer = layer;
            Log.Line("close gate: dismissed once for instance " + Id(layer) + " (instance is now finished)");
            return true;
        }

        // result panel went away: drop the pending delay but remember the instance
        public void Cancel()
        {
            due = -1f;
            fired = false;
        }

        // the instance finished without us clicking close (the player dismissed the
        // settled result by hand). Remember it as done so the driver stops touching the
        // leftover board; no close click is owed. A genuine new round calls Rearm().
        public void MarkDone(object layer)
        {
            if (layer == null) return;
            boundLayer = layer;
            doneLayer = layer;
            due = -1f;
            fired = true;
            Log.Line("close gate: instance finished by player close " + Id(layer));
        }

        // the same UI object started a brand new round (the game reuses the instance
        // when the player re-enters the mini-game), so the gate may fire again
        public void Rearm()
        {
            due = -1f;
            fired = false;
            doneLayer = null;
        }

        // the whole UI object is gone: everything may start over
        public void Reset()
        {
            boundLayer = null;
            doneLayer = null;
            due = -1f;
            fired = false;
        }

        static string Id(object layer)
        {
            try
            {
                Component c = layer as Component;
                if (c != null) return c.gameObject.name + "#" + c.gameObject.GetInstanceID();
            }
            catch { }
            return layer != null ? layer.GetType().Name : "null";
        }
    }
}

