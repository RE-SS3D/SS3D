using System;

namespace SS3D.Permissions
{
    /// <summary>One ban, as a line of the ban file (<see cref="BanStore"/>).</summary>
    [Serializable]
    public sealed class Ban
    {
        public int id;

        /// <summary>The name as it was typed; <see cref="BanRules.NameKey"/> is what a login is compared with.</summary>
        public string ckey;

        /// <summary>The internet address (<see cref="BanRules.AddressKey"/>), or empty. Personal data: nothing may show it.</summary>
        public string address;

        public string reason;

        public string admin;

        /// <summary>Unix seconds.</summary>
        public long bannedAt;

        /// <summary>Unix seconds; 0 is for good.</summary>
        public long expiresAt;

        public int round;

        public bool IsPermanent => expiresAt == 0;

        public bool HasAddress => !string.IsNullOrEmpty(address);

        public bool IsOver(long now) => !IsPermanent && now >= expiresAt;
    }
}
