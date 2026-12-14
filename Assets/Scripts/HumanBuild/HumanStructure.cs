using UnityEngine;

namespace PhysicalAI.HumanBuild
{
    // Root of the boxes being built in the human structure builder scene. Editor-only data, no runtime behaviour.
    [DisallowMultipleComponent]
    public sealed class HumanStructure : MonoBehaviour
    {
        [Tooltip("Lower-case letters/digits, e.g. cai or wang. Saved files are named human-<author>-NN.json.")]
        public string Author="";
        [Tooltip("A moved box drops onto the highest box (or the ground) under its footprint.")]
        public bool AutoDrop=true;
        [Tooltip("Set by Load / Save: saving again offers to overwrite this structure.")]
        public string LoadedId="";
        [TextArea(2,6)] public string LastCheck="";
    }
}
