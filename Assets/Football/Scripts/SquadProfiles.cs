using System;
using UnityEngine;

/// <summary>Starting eleven appearance profiles, keyed by club and shirt number.</summary>
internal static class SquadProfiles
{
    [Serializable]
    internal sealed class BodyFit
    {
        public float shoulderWidth = .181f;
        public float chestScale = 1f, waistScale = 1f;
        public float shirtHemDrop = .064f, sleeveLength = .167f;
        public float armScale = 1f, thighScale = 1f, calfScale = 1f;
        public float sockBelowKnee = .055f;
        public string bootColour, bootAccent;
    }

    [Serializable]
    internal sealed class Player
    {
        public string club = "", name = "";
        public int number = 0, portraitIndex;
        [NonSerialized] public PlayerStudio studio;
        public float heightCm = 0, build = 0, torsoLength = 1, shirtFit = 1, shortLength = .30f;
        public float lowerLegLengthOffset;
        public float neckLengthOffset;
        public bool fitAtlasKit;
        public bool detailLimbs;
        public bool useBodyFit;
        public BodyFit bodyFit;
        public BodyFit Fit => useBodyFit ? bodyFit : null;
    }

    [Serializable]
    sealed class Roster
    {
        public Player[] players = Array.Empty<Player>();
    }

    static Player[] players;

    internal static Player Find(string club, int number)
    {
        if (players == null)
        {
            var asset = Resources.Load<TextAsset>("SquadProfiles");
            players = asset ? JsonUtility.FromJson<Roster>(asset.text).players : Array.Empty<Player>();
            for (int i = 0; i < players.Length; i++) players[i].portraitIndex = i;
        }
        foreach (var player in players)
            if (player.club == club && player.number == number) return player;
        return null;
    }
}
