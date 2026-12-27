using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.Core
{
    [Serializable]
    public sealed class PrivacySave { public int version; }

    /// <summary>
    /// PROMPT_69: the ONE gate in front of everything that may collect data of the phone. Ads and consent start through <see cref="WhenAccepted"/>; later analytics (Firebase, GA4) must start through it too.
    /// The player's ACCEPT is saved once per phone (not per driver) under the save key "privacy", together with the version of the policy text. A higher <see cref="PolicyVersion"/> asks again.
    /// ACCEPT only means that the policy was shown and accepted. It is NOT consent for personalized ads: that question is asked by the Google form (<see cref="IConsentProvider"/>), which knows nothing of this class.
    /// </summary>
    public sealed class PrivacyGate
    {
        public const string SaveKey = "privacy";
        /// <summary>Raise this number when the text of the policy changes so much that every player must see the popup again.</summary>
        public const int PolicyVersion = 1;

        readonly ISaveService _save; readonly int _current; int _accepted;
        readonly List<Action> _waiting = new List<Action>(2);

        public PrivacyGate(ISaveService save) : this(save, PolicyVersion) { }
        /// <summary>Tests: a gate for another policy version.</summary>
        public PrivacyGate(ISaveService save, int currentVersion)
        {
            _save = save; _current = currentVersion;
            if (save != null && save.TryLoad(SaveKey, out PrivacySave d) && d != null) _accepted = d.version;
        }

        /// <summary>The current policy version was accepted on this phone.</summary>
        public bool Accepted => _accepted >= _current;
        public int AcceptedVersion => _accepted;

        /// <summary>Saves the answer at once and then starts everything that waited, each exactly once. A second call does nothing. If the phone cannot save, the game still goes on and the popup returns at the next start.</summary>
        public void Accept()
        {
            if (Accepted) return;
            _accepted = _current;
            if (_save != null && !_save.Save(SaveKey, new PrivacySave { version = _current })) Debug.LogWarning("[Privacy] the answer could not be saved; the popup returns at the next start");
            var all = _waiting.ToArray(); _waiting.Clear();
            foreach (var a in all) Run(a);
        }

        /// <summary>Runs the action now when the policy is accepted, otherwise once, right after ACCEPT. Without ACCEPT it never runs.</summary>
        public void WhenAccepted(Action start) { if (start == null) return; if (Accepted) Run(start); else _waiting.Add(start); }

        /// <summary>One service that fails must stop neither the others nor the game.</summary>
        static void Run(Action a) { try { a(); } catch (Exception e) { Debug.LogException(e); } }
    }
}