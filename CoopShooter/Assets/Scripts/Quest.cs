using System.Collections.Generic;
using UnityEngine;

// De missie (een "easter egg" zoals in Call of Duty Zombies):
// 1. Zoek samen de 3 onderdelen die verspreid over de map liggen (blauwgroen op de minimap).
// 2. Zet de stroom aan.
// 3. Bouw bij de werkbank het wonderwapen: het Straalkanon. Elke speler kan er één pakken.
// Wordt neergezet door de ZombieMap (en door de ArenaBuilder op een eigen map).
public static class Quest
{
    public const int PartsNeeded = 3;
    public static int Collected;
    public static readonly HashSet<PlayerMovement> Received = new HashSet<PlayerMovement>();

    public static bool Complete => Collected >= PartsNeeded;

    public static void Reset()
    {
        Collected = 0;
        Received.Clear();
    }
}
