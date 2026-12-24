using System;
using System.Collections.Generic;
using UnityEngine;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
using System.Globalization;
using Steamworks;
#endif

namespace LittlePlanet.PlanetSystem
{
    public sealed partial class PlanetSteamSession
    {
        private readonly List<PlanetLobby> publicWorlds = new();
        public IReadOnlyList<PlanetLobby> PublicWorlds => publicWorlds;
        public bool FindingPublic { get; private set; }
        public bool PublicSearchFailed { get; private set; }

#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
        private const string AccessKey = "littleplanet_access";
        private const string PublicAccessValue = "public";
        private const string FriendsAccessValue = "friends";
        private const string HostNameKey = "littleplanet_host_name";
        private const int PublicResultLimit = 64;
        private const float PublicRefreshSeconds = 10f;

        private CallResult<LobbyMatchList_t> publicLobbyList;
        private bool searchPublicWorlds;
        private float nextPublicSearch;

        internal void SetPublicDiscovery(bool active)
        {
            if (searchPublicWorlds == active) return;
            searchPublicWorlds = active;
            if (active) RefreshPublic();
            else ClearPublicSearch();
        }

        private void ClearPublicSearch()
        {
            publicLobbyList?.Cancel();
            FindingPublic = PublicSearchFailed = false;
            publicWorlds.Clear();
            nextPublicSearch = 0;
        }

        internal void RefreshPublic()
        {
            if (!searchPublicWorlds || !IsAvailable || HasLobby || IsBusy || FindingPublic || publicLobbyList == null) return;
            var equal = ELobbyComparison.k_ELobbyComparisonEqual;
            SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, GameValue, equal);
            SteamMatchmaking.AddRequestLobbyListStringFilter(VersionKey, ProtocolVersion, equal);
            SteamMatchmaking.AddRequestLobbyListStringFilter(AccessKey, PublicAccessValue, equal);
            SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(1);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(PublicResultLimit);
            SteamAPICall_t call = SteamMatchmaking.RequestLobbyList();
            FindingPublic = call != SteamAPICall_t.Invalid;
            PublicSearchFailed = !FindingPublic;
            nextPublicSearch = Time.realtimeSinceStartup + PublicRefreshSeconds;
            if (FindingPublic) publicLobbyList.Set(call);
        }

        private void UpdatePublicSearch(float now)
        {
            if (searchPublicWorlds && now >= nextPublicSearch) RefreshPublic();
        }

        private void OnPublicLobbyList(LobbyMatchList_t result, bool ioFailure)
        {
            FindingPublic = false;
            if (!searchPublicWorlds || !IsAvailable || HasLobby || IsBusy) return;
            publicWorlds.Clear();
            PublicSearchFailed = ioFailure;
            if (ioFailure) return;
            int count = (int)Math.Min((uint)PublicResultLimit, result.m_nLobbiesMatching);
            var seen = new HashSet<ulong>();
            for (int i = 0; i < count; i++)
            {
                CSteamID id = SteamMatchmaking.GetLobbyByIndex(i);
                if (!seen.Add(id.m_SteamID)) continue;
                if (TryReadPublicLobby(id, self, key => SteamMatchmaking.GetLobbyData(id, key), out var row))
                    publicWorlds.Add(row);
            }
            publicWorlds.Sort((first, second) => StringComparer.CurrentCultureIgnoreCase.Compare(first.WorldName, second.WorldName));
        }

        internal static bool TryReadPublicLobby(CSteamID id, CSteamID self, Func<string, string> read, out PlanetLobby row)
        {
            row = default;
            if (!id.IsValid() || !id.IsLobby() || !TryReadLobbyHost(read, out var host, out var access)
                || host == self || access != LobbyAccessMode.Public || read(FullKey) != "0"
                || !int.TryParse(read(CapacityKey), NumberStyles.None, CultureInfo.InvariantCulture, out int capacity)
                || !int.TryParse(read(MemberCountKey), NumberStyles.None, CultureInfo.InvariantCulture, out int members)
                || capacity < 2 || capacity > PlayerLimit || members < 1 || members >= capacity)
                return false;
            string hostName = read(HostNameKey);
            row = new PlanetLobby(id.m_SteamID, string.IsNullOrWhiteSpace(hostName) ? "Хост Steam" : hostName,
                read(WorldKey), members, capacity);
            return true;
        }
#else
        internal void SetPublicDiscovery(bool active) { }
        internal void RefreshPublic() { }
#endif
    }
}
