using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    /// <summary>Marks where a Command Hall fits next to an expansion's crystal field. Used by the enemy AI.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by ResetStatics below
    public class ExpansionSite : MonoBehaviour
    {
        public static readonly List<ExpansionSite> All = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        /// <summary>Is there already a building (anyone's) on this spot?</summary>
        public bool Taken
        {
            get
            {
                foreach (var e in Entity.All)
                    if (e is Building && e.IsAlive && GameUtil.FlatDistance(e.transform.position, transform.position) < 7f) return true;
                return false;
            }
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.6f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 2f, new Vector3(8f, 4f, 8f));
        }
    }
}
