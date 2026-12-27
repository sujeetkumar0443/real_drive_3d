using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Turns a windmill rotor or a wash brush at the maker's speed, only while a camera sees it.</summary>
    public sealed class CitySpinner : MonoBehaviour
    {
        [SerializeField] Vector3 degreesPerSecond;
        [SerializeField] Renderer body;
        public Vector3 DegreesPerSecond => degreesPerSecond;
        public void Configure(Vector3 speed, Renderer r) { degreesPerSecond = speed; body = r; }
        void Update() { if (body != null && body.enabled && body.isVisible) transform.Rotate(degreesPerSecond * Time.deltaTime); }
    }
}
