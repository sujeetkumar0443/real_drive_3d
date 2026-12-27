using UnityEngine;

namespace RealDrive.Levels
{
    /// <summary>One car of the garage. `id` is the model id of the player car prefab (PlayerCarInfo.modelId), which is what the game spawns.</summary>
    public sealed class CarInfo : ScriptableObject
    {
        public string id;
        public string displayName;
        [Tooltip("Player car prefab. The garage copies only its visual parts (Model, Wheels).")] public GameObject previewPrefab;
        [Tooltip("Optional; when empty the garage renders one snapshot.")] public Sprite thumbnail;
        public int price;
        public bool ownedByDefault;
        [Range(0f, 1f)] public float speed, power, handling, acceleration;
    }
}
