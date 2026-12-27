using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Marks a spawn point of the map (child of MapRoot/Spawns). Position + yaw are the car's start pose.</summary>
    public sealed class PlayerSpawnPoint : MonoBehaviour
    {
        [SerializeField] string label = "Spawn";
        public string Label { get => label; set => label = value; }
    }
}
