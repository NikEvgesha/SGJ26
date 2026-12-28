using System;
using System.Collections.Generic;
using UnityEngine;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
using System.Globalization;
using System.Runtime.InteropServices;
using Steamworks;
#endif

namespace LittlePlanet.PlanetSystem
{
    public enum JoinFailureKind { None, InvalidCode, NotFound, Transport, Offline, Full, Incompatible, FriendsOnly, AccessDenied, Rendezvous }
    public enum LobbyAccessMode { FriendsOnly, Public }

    public readonly struct PlanetLobby
    {
        public readonly ulong LobbyId;
        public readonly string Name;
        public readonly string WorldName;
        public readonly int Members, Capacity;

        public PlanetLobby(ulong lobbyId, string name, string worldName = null, int members = 0, int capacity = 0)
        {
            LobbyId = lobbyId;
            Name = name ?? "";
            Capacity = capacity;
            Members = Mathf.Clamp(members, 0, capacity);
            WorldName = string.IsNullOrWhiteSpace(worldName) ? "" : worldName.Trim();
        }
    }

    [DisallowMultipleComponent]
    public sealed partial class PlanetSteamSession : MonoBehaviour, ISurfaceLink
    {
        public bool IsAvailable { get; private set; }
        public bool IsHost { get; private set; }
        public bool HasLobby { get; private set; }
        public LobbyAccessMode LobbyAccess { get; private set; }
        public bool IsConnected => connectedPeers.Count != 0;
        public bool IsBusy { get; private set; }
        public string Status { get; private set; } = "Steam is unavailable on this platform.";
        public bool OverlayActive { get; private set; }
        public JoinFailureKind JoinFailure { get; private set; }
        public uint InvitationJoinRevision { get; private set; }
        internal ulong LaunchLobby { get; private set; }
        public bool FindingFriends => pendingFriendData.Count > 0 && Time.realtimeSinceStartup < friendDataDeadline;
        private readonly HashSet<ulong> pendingFriendData = new();
        private float friendDataDeadline;
        public IReadOnlyList<PlanetLobby> Friends => friends;
        public IReadOnlyCollection<ulong> ConnectedPeers => connectedPeers;
        public event Action<ulong, byte[]> Received;
        public event Action<ulong> PeerClosed;

        // Keep room for input, votes and clock updates. A delayed peer keeps
        // its own pending edits until Steam has drained the previous burst.
        internal bool CanStreamIce(ulong peer)
        {
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
            if (!peerById.TryGetValue(peer,out var remote) || !remote.Connected) return true;
            SteamNetConnectionRealTimeStatus_t status=default;
            SteamNetConnectionRealTimeLaneStatus_t lane=default;
            if (SteamNetworkingSockets.GetConnectionRealTimeStatus(remote.Connection,ref status,0,ref lane)==EResult.k_EResultOK)
            {
                int budget=Mathf.Clamp(status.m_nSendRateBytesPerSecond/10,8192,32768);
                return status.m_cbPendingReliable<budget && status.m_cbSentUnackedReliable<192*1024;
            }
#endif
            return true;
        }

        internal int? PeerPingMilliseconds(ulong peer)
        {
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
            if (!IsAvailable || !peerById.TryGetValue(peer, out var remote) || !remote.Connected) return null;
            SteamNetConnectionRealTimeStatus_t status = default;
            SteamNetConnectionRealTimeLaneStatus_t unusedLane = default;
            var result = SteamNetworkingSockets.GetConnectionRealTimeStatus(remote.Connection, ref status, 0, ref unusedLane);
            if (result == EResult.k_EResultOK && status.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected
                && status.m_nPing >= 0)
                return status.m_nPing;
#endif
            return null;
        }

        public const int PlayerLimit = 8;
        [SerializeField, Range(2, PlayerLimit)] private int lobbyCapacity = PlayerLimit;
        public int MaxPlayers => Mathf.Clamp(lobbyCapacity, 2, PlayerLimit);
        internal int SpawnSlot
        {
            get
            {
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
                if (HasLobby && !IsHost)
                {
                    int slot=1;
                    int count=SteamMatchmaking.GetNumLobbyMembers(lobby);
                    for (int i=0;i<count;i++)
                    {
                        var member=SteamMatchmaking.GetLobbyMemberByIndex(lobby,i);
                        if (member==self) return Mathf.Min(slot,PlayerLimit-1);
                        if (member!=owner) slot++;
                    }
                }
#endif
                return 0;
            }
        }
        private readonly List<PlanetLobby> friends = new();
        private readonly HashSet<ulong> connectedPeers = new();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Func<ulong, byte[], bool, bool> HostHitchSendForCheck;
#endif

        internal string GetPersonaName(ulong id)
        {
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
            if (!IsAvailable || id == 0)
                return null;
            if (id == LocalPeerId)
                return SteamFriends.GetPersonaName();

            var peer = new CSteamID(id);
            string name = SteamFriends.GetFriendPersonaName(peer);
            if (string.IsNullOrWhiteSpace(name) || name == "[unknown]")
            {
                SteamFriends.RequestUserInformation(peer, true);
                return null;
            }
            return name;
#else
            return null;
#endif
        }

#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX) && !DISABLESTEAMWORKS
        public ulong LobbyId => HasLobby ? lobby.m_SteamID : 0;
        public ulong LocalPeerId => IsAvailable ? self.m_SteamID : 0;
        public bool OverlayAvailable => IsAvailable && SteamUtils.IsOverlayEnabled();
        public string OverlayStatus
        {
            get
            {
                if (!IsAvailable)
                    return "Steam is offline.";
                if (OverlayActive)
                    return "Steam Overlay is open.";
                if (OverlayAvailable)
                    return "Steam Overlay is ready. Press Shift+Tab.";
                if (Application.isEditor)
                    return "Check Steam Overlay in the Windows build instead of the Unity Editor.";
                if (Time.realtimeSinceStartup < 8f)
                    return "Waiting for Steam Overlay...";
                return "Steam Overlay did not start. Check Steam → Settings → In Game, then restart LittlePlanet with Steam open.";
            }
        }

        // LittlePlanet publishes one listen socket, so use Steam's default virtual port.
        private const int VirtualPort = 0;
        private const int MaxPacketBytes = 256 * 1024;
        private const float ConnectTimeout = 20f;
        private const float MembershipTimeout = 5f;
        private const string GameKey = "game";
        private const string GameValue = "LittlePlanet.SnowCrew";
        private const string VersionKey = "protocol";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static string ProtocolVersion => "station-27-dev1-" + PlanetLayout.Active.Revision;
#else
        private static string ProtocolVersion => "station-27-" + PlanetLayout.Active.Revision;
#endif
        private const string HostKey = "littleplanet_host";
        private const string FullKey = "littleplanet_full";
        private const string MemberCountKey = "littleplanet_members";
        private const string CapacityKey = "littleplanet_capacity";
        private const string WorldKey = "littleplanet_world";
        private const EFriendFlags FriendFlags = EFriendFlags.k_EFriendFlagImmediate;

        private sealed class RemotePeer
        {
            public readonly HSteamNetConnection Connection;
            public readonly CSteamID User;
            public float Deadline;
            public bool Accepted;
            public bool Connected;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            public float NextSendFailureLog, NextReceiveFailureLog;
#endif

            public RemotePeer(HSteamNetConnection connection, CSteamID user, float deadline, bool accepted)
            {
                Connection = connection;
                User = user;
                Deadline = deadline;
                Accepted = accepted;
            }
        }

        private static bool steamApiActive;
        private static bool quitting;
        private static uint appId;
        private static string initializationStatus;
        private static PlanetSteamSession apiOwner;
        private readonly Dictionary<ulong, string> friendCandidates = new();
        private readonly Dictionary<HSteamNetConnection, RemotePeer> peers = new();
        private readonly Dictionary<ulong, RemotePeer> peerById = new();
        private readonly List<RemotePeer> framePeers = new();
        private readonly IntPtr[] incoming = new IntPtr[32];
        private CSteamID self;
        private CSteamID lobby;
        private CSteamID owner;
        private HSteamListenSocket listener;
        private float nextLobbyCheck;
        private bool ownsApi;
        private bool launchLobbyChecked;
        private bool reportedOverlayAvailable;
        private bool lobbyRequestPending;
        private bool cancelledLobbyRequest;
        private string pendingWorldName;
        private LobbyAccessMode pendingLobbyAccess;
        private ulong invitedLobby;
        private CallResult<LobbyCreated_t> lobbyCreated;
        private CallResult<LobbyEnter_t> lobbyEntered;
        private Callback<GameLobbyJoinRequested_t> inviteReceived;
        private Callback<GameRichPresenceJoinRequested_t> presenceJoinRequested;
        private Callback<LobbyDataUpdate_t> lobbyDataUpdated;
        private Callback<LobbyChatUpdate_t> lobbyMembersChanged;
        private Callback<SteamNetConnectionStatusChangedCallback_t> connectionChanged;
        private Callback<SteamServersConnected_t> steamConnected;
        private Callback<SteamServersDisconnected_t> steamDisconnected;
        private Callback<GameOverlayActivated_t> overlayChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSteamState()
        {
            Application.quitting -= OnApplicationQuitting;
            ShutdownApi();
            quitting = false;
            initializationStatus = null;
            apiOwner = null;
        }

        // Steam's launcher injects the overlay before Unity creates its graphics device.
        // This managed hook also starts Steam before the splash and first scene.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void InitializeSteamEarly()
        {
            if (!Application.isEditor && !Application.isBatchMode)
                InitializeApi();
        }

        private static bool InitializeApi()
        {
            if (steamApiActive)
                return true;
            initializationStatus = "Open Steam, then restart LittlePlanet.";
            try
            {
                if (SteamAPI.InitEx(out string error) != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    Debug.Log("Steam initialization did not complete: " + error);
                    return false;
                }

                steamApiActive = true;
                appId = SteamUtils.GetAppID().m_AppId;
                string expected = Environment.GetEnvironmentVariable("LITTLEPLANET_STEAM_APP_ID");
                if (!string.IsNullOrEmpty(expected)
                    && (!uint.TryParse(expected, NumberStyles.None, CultureInfo.InvariantCulture, out uint expectedAppId)
                        || expectedAppId == 0 || expectedAppId != appId))
                {
                    initializationStatus = $"Steam App ID {appId} does not match LITTLEPLANET_STEAM_APP_ID.";
                    ShutdownApi();
                    return false;
                }

                // Resolve the player before the first scene can draw a local suit.
                BindProfile(SteamUser.GetSteamID());
                Application.quitting += OnApplicationQuitting;
                return true;
            }
            catch (Exception exception) when (exception is DllNotFoundException
                or EntryPointNotFoundException or BadImageFormatException)
            {
                initializationStatus = "Steam native library is unavailable.";
                Debug.LogWarning(exception.Message);
                ShutdownApi();
                return false;
            }
        }

        private static void BindProfile(CSteamID id)
        {
            if (id.IsValid()) SuitStyle.UseProfile(id.m_SteamID);
            else if (SuitStyle.ProfileId==0) SuitStyle.UseProfile(0,awaitingSteam:true);
        }

        private static void OnApplicationQuitting()
        {
            quitting = true;
            if (apiOwner == null)
                ShutdownApi();
        }

        private static void ShutdownApi()
        {
            Application.quitting -= OnApplicationQuitting;
            if (!steamApiActive)
                return;
            steamApiActive = false;
            appId = 0;
            SteamAPI.Shutdown();
        }

        private void Awake()
        {
            if (TryReadLobbyArgument(Environment.GetCommandLineArgs(),out ulong id))
            {
                LaunchLobby=id;
                launchLobbyChecked=true;
            }
        }

        private void Start()
        {
            if (Application.isBatchMode) return;
            if (apiOwner != null)
            {
                Status = "Another Steam session already controls this process.";
                return;
            }
            if (!InitializeApi())
            {
                Status = initializationStatus;
                return;
            }

            try
            {
                ownsApi = true;
                apiOwner = this;
                self = SteamUser.GetSteamID();
                // A connection outage must not move an offline fitting into a shared profile.
                BindProfile(self);
                IsAvailable = SteamUser.BLoggedOn();
                Status = IsAvailable ? "Steam ready." : "Steam is connecting.";
                lobbyCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
                lobbyEntered = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
                publicLobbyList = CallResult<LobbyMatchList_t>.Create(OnPublicLobbyList);
                inviteReceived = Callback<GameLobbyJoinRequested_t>.Create(invite => ReceiveInvite(invite.m_steamIDLobby.m_SteamID));
                presenceJoinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(request =>
                {
                    if (TryReadLobbyArgument(request.m_rgchConnect.Split(' ', StringSplitOptions.RemoveEmptyEntries), out ulong id))
                        ReceiveInvite(id);
                });
                overlayChanged = Callback<GameOverlayActivated_t>.Create(change =>
                {
                    if (change.m_nAppID.m_AppId == appId)
                    {
                        OverlayActive = change.m_bActive != 0;
                        Debug.Log($"Steam Overlay {(OverlayActive ? "opened" : "closed")} for App ID {appId}.");
                    }
                });
                lobbyDataUpdated = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdated);
                lobbyMembersChanged = Callback<LobbyChatUpdate_t>.Create(change =>
                {
                    if (HasLobby && change.m_ulSteamIDLobby == lobby.m_SteamID)
                        CheckLobby();
                });
                connectionChanged = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnConnectionChanged);
                steamConnected = Callback<SteamServersConnected_t>.Create(_ =>
                {
                    self = SteamUser.GetSteamID();
                    BindProfile(self);
                    IsAvailable = true;
                    Status = "Steam ready.";
                    ReadLaunchLobby();
                });
                steamDisconnected = Callback<SteamServersDisconnected_t>.Create(_ =>
                {
                    if (!IsHost && (IsBusy || HasLobby)) JoinFailure = JoinFailureKind.Offline;
                    EndLobby("Steam disconnected.");
                    IsAvailable = false;
                    OverlayActive = false;
                    invitedLobby = 0;
                    friends.Clear();
                    ClearPublicSearch();
                });
                SteamNetworkingUtils.InitRelayNetworkAccess();
                if (IsAvailable)
                    ReadLaunchLobby();
            }
            catch (Exception exception) when (exception is DllNotFoundException
                or EntryPointNotFoundException or BadImageFormatException)
            {
                Status = "Steam native library is unavailable.";
                Debug.LogWarning(exception.Message);
                Shutdown();
            }
        }

        private void ReceiveInvite(ulong id)
        {
            if (WorldSave.Preview || !IsAvailable || id == LobbyId || id == LaunchLobby)
                return;
            CSteamID target = new(id);
            if (!target.IsValid() || !target.IsLobby())
                return;
            if (HasLobby || lobbyRequestPending)
                EndLobby("Switching Steam lobbies...");
            if (lobbyRequestPending)
                invitedLobby = id;
            else
                JoinFromInvitation(id);
        }

        private void JoinFromInvitation(ulong id)
        {
            LogJoin("request-source", "source=invite");
            InvitationJoinRevision++;
            Join(id);
        }

        // A cold launch offers the invitation on the home screen. Live Steam
        // invites still use the normal in-game callback above.
        private void ReadLaunchLobby()
        {
            if (launchLobbyChecked)
                return;
            launchLobbyChecked = true;
            if (SteamApps.GetLaunchCommandLine(out string commandLine, 2048) > 0
                && TryReadLobbyArgument(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries), out ulong id))
                LaunchLobby=id;
        }

        private static bool TryReadLobbyArgument(string[] args, out ulong id)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "+connect_lobby"
                    && ulong.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out id))
                    return true;
            }
            id = 0;
            return false;
        }

        public void Host(string worldName = null, LobbyAccessMode access = LobbyAccessMode.FriendsOnly)
        {
            if (!CanStartLobby())
                return;
            var title = worldName?.Trim();
            if (string.IsNullOrEmpty(title))
                title = "Экватор";
            SteamAPICall_t call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePrivate, MaxPlayers);
            if (call == SteamAPICall_t.Invalid)
            {
                Status = "Steam could not create a lobby.";
                return;
            }

            pendingWorldName = title;
            pendingLobbyAccess = access == LobbyAccessMode.Public ? LobbyAccessMode.Public : LobbyAccessMode.FriendsOnly;
            BeginLobbyRequest("Creating a Steam lobby...");
            lobbyCreated.Set(call);
        }

        public void Join(ulong lobbyId)
        {
            JoinFailure = IsAvailable ? JoinFailureKind.None : JoinFailureKind.Offline;
            if (!CanStartLobby())
            {
                LogJoin("lobby-request-blocked", $"available={IsAvailable} hasLobby={HasLobby} pending={lobbyRequestPending}");
                return;
            }

            CSteamID target = new(lobbyId);
            if (!target.IsValid() || !target.IsLobby())
            {
                JoinFailure = JoinFailureKind.InvalidCode;
                Status = "The Steam lobby ID is invalid.";
                LogJoin("lobby-request-invalid", "reason=invalid-id-type");
                return;
            }

            SteamAPICall_t call = SteamMatchmaking.JoinLobby(target);
            if (call == SteamAPICall_t.Invalid)
            {
                JoinFailure = JoinFailureKind.Transport;
                Status = "Steam could not start joining this lobby.";
                LogJoin("lobby-request-failed", "reason=invalid-api-call");
                return;
            }

            LogJoin("lobby-request-started", "");
            BeginLobbyRequest("Joining a Steam lobby...");
            lobbyEntered.Set(call);
        }

        private bool CanStartLobby() => !WorldSave.Preview && IsAvailable && !HasLobby && !lobbyRequestPending;

        private void BeginLobbyRequest(string status)
        {
            LaunchLobby=0;
            lobbyRequestPending = true;
            cancelledLobbyRequest = false;
            IsBusy = true;
            Status = status;
        }

        private bool FinishLobbyRequest(ulong id, bool success, string failure)
        {
            lobbyRequestPending = false;
            IsBusy = false;
            if (cancelledLobbyRequest || !IsAvailable)
            {
                if (success)
                    SteamMatchmaking.LeaveLobby(new CSteamID(id));
                return false;
            }

            if (!success)
                Status = failure;
            return success;
        }

        private void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            bool success = !ioFailure && result.m_eResult == EResult.k_EResultOK;
            if (!FinishLobbyRequest(result.m_ulSteamIDLobby, success, "Could not create a Steam lobby."))
                return;

            lobby = new CSteamID(result.m_ulSteamIDLobby);
            owner = self;
            HasLobby = true;
            IsHost = true;
            LobbyAccess = pendingLobbyAccess;
            listener = SteamNetworkingSockets.CreateListenSocketP2P(VirtualPort, 0, null);
            ELobbyType type = LobbyAccess == LobbyAccessMode.Public ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypeFriendsOnly;
            if (listener == HSteamListenSocket.Invalid ||
                !SteamMatchmaking.SetLobbyJoinable(lobby, false) ||
                !PublishLobbyMetadata(self.m_SteamID, pendingWorldName, SteamFriends.GetPersonaName(), LobbyAccess,
                    (key, value) => SteamMatchmaking.SetLobbyData(lobby, key, value)) ||
                !PublishRoomCounts() || !SteamMatchmaking.SetLobbyType(lobby, type) ||
                !SteamMatchmaking.SetLobbyJoinable(lobby, true))
            {
                EndLobby("Could not publish the LittlePlanet lobby.");
                return;
            }

            Status = LobbyAccess == LobbyAccessMode.Public ? "Public Steam lobby is ready." : "Waiting for a Steam friend.";
            LogJoin("lobby-published", $"mode={LobbyAccess} port={VirtualPort} capacity={MaxPlayers} {RelayStatus()}");
            SteamFriends.SetRichPresence("connect", $"+connect_lobby {LobbyId}");
        }

        internal static bool PublishLobbyMetadata(ulong host, string worldName, string hostName, LobbyAccessMode access,
            Func<string, string, bool> publish)
            => publish(VersionKey, ProtocolVersion)
                && publish(HostKey, host.ToString(CultureInfo.InvariantCulture))
                && publish(WorldKey, worldName)
                && publish(HostNameKey, hostName ?? "")
                && publish(AccessKey, access == LobbyAccessMode.Public ? PublicAccessValue : FriendsAccessValue)
                && publish(GameKey, GameValue);

        private void OnLobbyEntered(LobbyEnter_t result, bool ioFailure)
        {
            bool success = !ioFailure
                && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
            LogJoin("lobby-enter-result", $"response={(EChatRoomEnterResponse)result.m_EChatRoomEnterResponse} ioFailure={ioFailure}");
            string failure = ioFailure ? "Could not reach the Steam lobby."
                : $"Could not join the Steam lobby ({(EChatRoomEnterResponse)result.m_EChatRoomEnterResponse}).";
            bool cancelled = cancelledLobbyRequest;
            if (!FinishLobbyRequest(result.m_ulSteamIDLobby, success, failure))
            {
                if (!cancelled)
                    JoinFailure = ioFailure ? JoinFailureKind.Transport : ClassifyJoinResponse((EChatRoomEnterResponse)result.m_EChatRoomEnterResponse);
                return;
            }

            lobby = new CSteamID(result.m_ulSteamIDLobby);
            HasLobby = true;
            owner = SteamMatchmaking.GetLobbyOwner(lobby);
            if (!TryGetLittlePlanetLobbyHost(lobby, out CSteamID advertisedHost, out LobbyAccessMode access) || advertisedHost != owner)
            {
                JoinFailure = JoinFailureKind.Incompatible;
                LogJoin("lobby-validation-failed", "reason=incompatible-metadata-or-owner");
                EndLobby("No compatible LittlePlanet lobby with the advertised owner.");
                return;
            }
            LobbyAccess = access;
            if (!CanUseLobbyIdentity(owner))
            {
                JoinFailure = access == LobbyAccessMode.FriendsOnly ? JoinFailureKind.FriendsOnly : JoinFailureKind.AccessDenied;
                LogJoin("lobby-validation-failed", $"reason=access mode={access}");
                EndLobby("The LittlePlanet lobby does not allow this account.");
                return;
            }
            if (!IsLobbyPeer(owner))
            {
                JoinFailure = JoinFailureKind.Incompatible;
                LogJoin("lobby-validation-failed", "reason=owner-membership");
                EndLobby("The LittlePlanet owner is no longer in the lobby.");
                return;
            }

            LogJoin("lobby-validated", $"mode={access} members={SteamMatchmaking.GetNumLobbyMembers(lobby)}");
            SteamNetworkingIdentity identity = default;
            identity.SetSteamID(owner);
            HSteamNetConnection connection = SteamNetworkingSockets.ConnectP2P(ref identity, VirtualPort, 0, null);
            if (connection == HSteamNetConnection.Invalid)
            {
                JoinFailure = JoinFailureKind.Transport;
                LogJoin("p2p-start-failed", "reason=invalid-connection");
                EndLobby("Could not open the Steam P2P connection.");
                return;
            }

            TrackPeer(connection, owner, ConnectTimeout, true);
            LogJoin("p2p-started", $"port={VirtualPort} {RelayStatus()}");
            IsBusy = true;
            Status = "Connecting through Steam P2P...";
        }

        private void LogJoin(string stage, string data)
        {
            PlayLog.Event($"steam {stage} host={IsHost} connected={connectedPeers.Count}");
            Debug.Log($"[LittlePlanet.Join] role={(IsHost ? "host" : "guest")} app={appId} wire={ProtocolVersion} stage={stage} seconds={Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture)} {data}");
        }

        private static string RelayStatus()
        {
            var availability = SteamNetworkingUtils.GetRelayNetworkStatus(out var relay);
            var authentication = SteamNetworkingSockets.GetAuthenticationStatus(out _);
            return $"relay={availability} config={relay.m_eAvailNetworkConfig} anyRelay={relay.m_eAvailAnyRelay} auth={authentication}";
        }

        internal static JoinFailureKind ClassifyConnectionFailure(ESteamNetworkingConnectionState state, int reason, bool wasConnected)
            => !wasConnected && state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally
                && reason == (int)ESteamNetConnectionEnd.k_ESteamNetConnectionEnd_Misc_P2P_Rendezvous
                ? JoinFailureKind.Rendezvous : JoinFailureKind.Transport;

        internal static JoinFailureKind ClassifyJoinResponse(EChatRoomEnterResponse response) => response switch
        {
            EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist => JoinFailureKind.NotFound,
            EChatRoomEnterResponse.k_EChatRoomEnterResponseFull => JoinFailureKind.Full,
            EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed or EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned
                or EChatRoomEnterResponse.k_EChatRoomEnterResponseLimited or EChatRoomEnterResponse.k_EChatRoomEnterResponseCommunityBan
                or EChatRoomEnterResponse.k_EChatRoomEnterResponseMemberBlockedYou
                or EChatRoomEnterResponse.k_EChatRoomEnterResponseYouBlockedMember => JoinFailureKind.AccessDenied,
            _ => JoinFailureKind.Transport
        };

        private static bool TryGetLittlePlanetLobbyHost(CSteamID id, out CSteamID host, out LobbyAccessMode access) =>
            TryReadLobbyHost(key => SteamMatchmaking.GetLobbyData(id, key), out host, out access);

        internal static bool TryReadLobbyHost(Func<string, string> read, out CSteamID host, out LobbyAccessMode access)
        {
            host = default;
            access = LobbyAccessMode.FriendsOnly;
            if (read(GameKey) != GameValue || read(VersionKey) != ProtocolVersion
                || !ulong.TryParse(read(HostKey), NumberStyles.None, CultureInfo.InvariantCulture, out ulong hostId))
                return false;
            string mode = read(AccessKey);
            if (mode == PublicAccessValue) access = LobbyAccessMode.Public;
            else if (!string.IsNullOrEmpty(mode) && mode != FriendsAccessValue) return false;
            host = new CSteamID(hostId);
            return host.IsValid() && host.GetEAccountType() == EAccountType.k_EAccountTypeIndividual;
        }

        internal static bool LobbyAllowsUser(LobbyAccessMode access, bool isFriend) =>
            access == LobbyAccessMode.Public || access == LobbyAccessMode.FriendsOnly && isFriend;

        private bool CanUseLobbyIdentity(CSteamID user) => HasLobby && user != self && user.IsValid()
            && user.GetEAccountType() == EAccountType.k_EAccountTypeIndividual && (IsHost || user == owner)
            && LobbyAllowsUser(LobbyAccess, LobbyAccess == LobbyAccessMode.FriendsOnly && SteamFriends.HasFriend(user, FriendFlags));

        private bool IsLobbyPeer(CSteamID user)
        {
            return CanUseLobbyIdentity(user) && LobbyContainsPeer(user, owner, SteamMatchmaking.GetLobbyOwner(lobby),
                SteamMatchmaking.GetNumLobbyMembers(lobby), i => SteamMatchmaking.GetLobbyMemberByIndex(lobby, i));
        }

        internal static bool LobbyContainsPeer(CSteamID user, CSteamID expectedOwner, CSteamID currentOwner, int members,
            Func<int, CSteamID> memberAt)
        {
            if (currentOwner != expectedOwner) return false;
            for (int i = 0; i < members; i++)
            {
                if (memberAt(i) == user) return true;
            }
            return false;
        }

        public void Invite()
        {
            if (!HasLobby || !IsHost || SteamMatchmaking.GetNumLobbyMembers(lobby) >= MaxPlayers)
                return;
            if (OverlayAvailable)
                SteamFriends.ActivateGameOverlayInviteDialog(lobby);
            else
                Status = OverlayStatus;
        }

        public void OpenOverlay()
        {
            if (OverlayAvailable)
                SteamFriends.ActivateGameOverlay("Friends");
            else
                Status = OverlayStatus;
        }

        public void RefreshFriends()
        {
            if (!IsAvailable)
                return;

            friends.Clear();
            friendCandidates.Clear();
            pendingFriendData.Clear();
            friendDataDeadline = Time.realtimeSinceStartup + 3f;
            int count = SteamFriends.GetFriendCount(FriendFlags);
            for (int i = 0; i < count; i++)
            {
                CSteamID friend = SteamFriends.GetFriendByIndex(i, FriendFlags);
                if (!SteamFriends.GetFriendGamePlayed(friend, out FriendGameInfo_t game)
                    || game.m_gameID.AppID().m_AppId != appId || !game.m_steamIDLobby.IsValid()
                    || game.m_steamIDLobby == lobby || friendCandidates.ContainsKey(game.m_steamIDLobby.m_SteamID))
                    continue;
                friendCandidates.Add(game.m_steamIDLobby.m_SteamID, SteamFriends.GetFriendPersonaName(friend));
                if (SteamMatchmaking.RequestLobbyData(game.m_steamIDLobby)) pendingFriendData.Add(game.m_steamIDLobby.m_SteamID);
                AddFriendLobby(game.m_steamIDLobby);
            }
        }

        private void OnLobbyDataUpdated(LobbyDataUpdate_t result)
        {
            if (result.m_ulSteamIDLobby != result.m_ulSteamIDMember || !friendCandidates.ContainsKey(result.m_ulSteamIDLobby))
                return;

            pendingFriendData.Remove(result.m_ulSteamIDLobby);
            friends.RemoveAll(friend => friend.LobbyId == result.m_ulSteamIDLobby);
            if (result.m_bSuccess != 0)
                AddFriendLobby(new CSteamID(result.m_ulSteamIDLobby));
        }

        private void AddFriendLobby(CSteamID id)
        {
            if (!TryGetLittlePlanetLobbyHost(id, out CSteamID host, out _) || !SteamFriends.HasFriend(host, FriendFlags))
                return;
            if (SteamMatchmaking.GetLobbyData(id, FullKey) == "1")
                return;
            string name = SteamFriends.GetFriendPersonaName(host);
            int.TryParse(SteamMatchmaking.GetLobbyData(id, MemberCountKey), NumberStyles.None, CultureInfo.InvariantCulture, out int members);
            int.TryParse(SteamMatchmaking.GetLobbyData(id, CapacityKey), NumberStyles.None, CultureInfo.InvariantCulture, out int capacity);
            friends.Add(new PlanetLobby(id.m_SteamID, string.IsNullOrEmpty(name) ? friendCandidates[id.m_SteamID] : name,
                SteamMatchmaking.GetLobbyData(id, WorldKey), members, Mathf.Clamp(capacity, 0, PlayerLimit)));
        }

        private void Update()
        {
            if (!ownsApi)
                return;
            SteamAPI.RunCallbacks();
            if (!IsAvailable)
                return;
            if (!reportedOverlayAvailable && OverlayAvailable)
            {
                reportedOverlayAvailable = true;
                Debug.Log($"Steam Overlay available for App ID {appId}.");
            }

            if (invitedLobby != 0 && !lobbyRequestPending)
            {
                ulong id = invitedLobby;
                invitedLobby = 0;
                JoinFromInvitation(id);
            }

            float now = Time.realtimeSinceStartup;
            UpdatePublicSearch(now);
            if (!HasLobby)
                return;
            if (now >= nextLobbyCheck)
            {
                nextLobbyCheck = now + 1;
                CheckLobby();
            }

            framePeers.Clear();
            framePeers.AddRange(peers.Values);
            foreach (RemotePeer remote in framePeers)
            {
                if (!peers.ContainsKey(remote.Connection))
                    continue;
                if (remote.Connected)
                    ReceivePackets(remote);
                else if (now >= remote.Deadline)
                {
                    LogJoin("p2p-timeout", $"mode={LobbyAccess} phase={(remote.Accepted ? "connection" : "membership")} {RelayStatus()}");
                    DisconnectPeer(remote, "Steam P2P connection timed out.");
                }
                else if (!remote.Accepted && IsLobbyPeer(remote.User))
                    AcceptPeer(remote);
            }
        }

        private void CheckLobby()
        {
            if (SteamMatchmaking.GetLobbyOwner(lobby) != owner)
            {
                if (!IsHost) JoinFailure = JoinFailureKind.NotFound;
                EndLobby("The host left the lobby.");
                return;
            }

            framePeers.Clear();
            framePeers.AddRange(peers.Values);
            foreach (RemotePeer remote in framePeers)
            {
                if (remote.Accepted && !IsLobbyPeer(remote.User))
                    DisconnectPeer(remote, "A player left the Steam lobby.");
            }

            if (IsHost) PublishRoomCounts();
        }

        private bool PublishRoomCounts()
        {
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
            bool Set(string key, string value) => SteamMatchmaking.GetLobbyData(lobby, key) == value
                || SteamMatchmaking.SetLobbyData(lobby, key, value);
            return Set(FullKey, count >= MaxPlayers ? "1" : "0")
                & Set(MemberCountKey, count.ToString(CultureInfo.InvariantCulture))
                & Set(CapacityKey, MaxPlayers.ToString(CultureInfo.InvariantCulture));
        }

        private void OnConnectionChanged(SteamNetConnectionStatusChangedCallback_t change)
        {
            ESteamNetworkingConnectionState state = change.m_info.m_eState;
            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting
                && listener != HSteamListenSocket.Invalid && change.m_info.m_hListenSocket == listener)
            {
                if (peers.ContainsKey(change.m_hConn))
                    return;

                CSteamID user = change.m_info.m_identityRemote.GetSteamID();
                if (!IsHost || !CanUseLobbyIdentity(user)
                    || peerById.ContainsKey(user.m_SteamID) || peers.Count >= MaxPlayers - 1)
                {
                    LogJoin("p2p-rejected", $"mode={LobbyAccess} host={IsHost} duplicate={peerById.ContainsKey(user.m_SteamID)} capacity={peers.Count >= MaxPlayers - 1}");
                    SteamNetworkingSockets.CloseConnection(change.m_hConn, 0, "Lobby peer only", false);
                    return;
                }

                // Steam may dispatch the socket request before it delivers the lobby member update.
                RemotePeer pending = TrackPeer(change.m_hConn, user, MembershipTimeout, false);
                bool member = IsLobbyPeer(user);
                LogJoin("p2p-request-received", $"mode={LobbyAccess} alreadyMember={member}");
                if (member)
                    AcceptPeer(pending);
                return;
            }

            if (!peers.TryGetValue(change.m_hConn, out RemotePeer remote))
                return;

            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer
                || state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
            {
                int reason = change.m_info.m_eEndReason;
                LogJoin("p2p-closed", $"connection={remote.Connection} mode={LobbyAccess} state={state} endReason={reason} connected={remote.Connected} {RelayStatus()}");
                DisconnectPeer(remote, "A Steam P2P connection closed.", ClassifyConnectionFailure(state, reason, remote.Connected));
                return;
            }
            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_FindingRoute)
                LogJoin("p2p-finding-route", $"mode={LobbyAccess} {RelayStatus()}");
            if (state != ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected)
                return;

            if (change.m_info.m_identityRemote.GetSteamID() != remote.User || !IsLobbyPeer(remote.User))
            {
                LogJoin("p2p-identity-rejected", $"mode={LobbyAccess} identityMatches={change.m_info.m_identityRemote.GetSteamID() == remote.User}");
                DisconnectPeer(remote, "Steam P2P identity did not match the lobby.");
                return;
            }

            remote.Connected = true;
            LogJoin("p2p-connected", $"connection={remote.Connection} mode={LobbyAccess}");
            connectedPeers.Add(remote.User.m_SteamID);
            IsBusy = false;
            Status = IsHost ? $"Steam lobby: {connectedPeers.Count + 1}/{MaxPlayers} connected."
                : "Steam P2P connected.";
        }

        private RemotePeer TrackPeer(HSteamNetConnection connection, CSteamID user, float timeout, bool accepted)
        {
            RemotePeer remote = new(connection, user, Time.realtimeSinceStartup + timeout, accepted);
            peers.Add(connection, remote);
            peerById.Add(user.m_SteamID, remote);
            return remote;
        }

        private void AcceptPeer(RemotePeer remote)
        {
            var result = SteamNetworkingSockets.AcceptConnection(remote.Connection);
            LogJoin("p2p-accept-result", $"mode={LobbyAccess} result={result}");
            if (result != EResult.k_EResultOK)
            {
                DisconnectPeer(remote, "Steam could not accept a peer.");
                return;
            }
            remote.Accepted = true;
            remote.Deadline = Time.realtimeSinceStartup + ConnectTimeout;
        }

        public bool Send(byte[] payload, bool reliable)
        {
            if (!IsConnected || !IsValidPayload(payload))
                return false;

            using PinnedPacket packet = new(payload);
            bool succeeded = true;
            foreach (RemotePeer remote in peers.Values)
            {
                if (remote.Connected)
                    succeeded &= SendPacket(remote, packet.Pointer, payload.Length, reliable);
            }
            return succeeded;
        }

        public bool SendTo(ulong peerId, byte[] payload, bool reliable)
        {
            if (!IsValidPayload(payload))
                return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (HostHitchSendForCheck != null) return HostHitchSendForCheck(peerId, payload, reliable);
#endif
            if (!peerById.TryGetValue(peerId, out RemotePeer remote) || !remote.Connected)
                return false;

            using PinnedPacket packet = new(payload);
            return SendPacket(remote, packet.Pointer, payload.Length, reliable);
        }

        private static bool IsValidPayload(byte[] payload)
            => payload != null && payload.Length > 0 && payload.Length <= MaxPacketBytes;

        private bool SendPacket(RemotePeer remote, IntPtr data, int length, bool reliable)
        {
            int flags = reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoDelay;
            var result = SteamNetworkingSockets.SendMessageToConnection(remote.Connection, data, (uint)length, flags, out _);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (result != EResult.k_EResultOK && (reliable || result != EResult.k_EResultIgnored)
                && Time.realtimeSinceStartup >= remote.NextSendFailureLog)
            {
                remote.NextSendFailureLog = Time.realtimeSinceStartup + 1f;
                LogJoin("p2p-send-failed", $"connection={remote.Connection} result={result} reliable={reliable} bytes={length}");
            }
#endif
            return result == EResult.k_EResultOK;
        }

        private readonly struct PinnedPacket : IDisposable
        {
            private readonly GCHandle handle;
            public IntPtr Pointer => handle.AddrOfPinnedObject();
            public PinnedPacket(byte[] payload) => handle = GCHandle.Alloc(payload, GCHandleType.Pinned);
            public void Dispose() => handle.Free();
        }

        private void ReceivePackets(RemotePeer remote)
        {
            int count = SteamNetworkingSockets.ReceiveMessagesOnConnection(remote.Connection, incoming, incoming.Length);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (count < 0 && Time.realtimeSinceStartup >= remote.NextReceiveFailureLog)
            {
                remote.NextReceiveFailureLog = Time.realtimeSinceStartup + 1f;
                LogJoin("p2p-receive-failed", $"connection={remote.Connection} result={count}");
            }
#endif
            for (int i = 0; i < count; i++)
            {
                IntPtr pointer = incoming[i];
                byte[] payload = null;
                try
                {
                    SteamNetworkingMessage_t message = SteamNetworkingMessage_t.FromIntPtr(pointer);
                    if (!remote.Connected || message.m_cbSize <= 0 || message.m_cbSize > MaxPacketBytes)
                        continue;
                    payload = new byte[message.m_cbSize];
                    Marshal.Copy(message.m_pData, payload, 0, payload.Length);
                    Received?.Invoke(remote.User.m_SteamID, payload);
                }
                catch (Exception exception)
                {
                    string header = payload is { Length: >= 2 } ? $"wireOrTag={payload[0]} kindOrSequence={payload[1]}" : "no-header";
                    LogJoin("packet-handler-error", $"bytes={payload?.Length ?? 0} {header} type={exception.GetType().Name}");
                    Debug.LogException(exception);
                }
                finally
                {
                    SteamNetworkingMessage_t.Release(pointer);
                }
            }
        }

        private void ClosePeer(RemotePeer remote)
        {
            SteamNetworkingSockets.CloseConnection(remote.Connection, 0, null, false);
            remote.Connected = false;
            connectedPeers.Remove(remote.User.m_SteamID);
            peerById.Remove(remote.User.m_SteamID);
            peers.Remove(remote.Connection);
            PeerClosed?.Invoke(remote.User.m_SteamID);
        }

        private void DisconnectPeer(RemotePeer remote, string status, JoinFailureKind failure = JoinFailureKind.Transport)
        {
            if (!IsHost)
            {
                JoinFailure = failure;
                EndLobby(status);
                return;
            }
            ClosePeer(remote);
            Status = status;
        }

        public void Leave()
        {
            invitedLobby = 0;
            EndLobby(IsAvailable ? "Left the Steam lobby." : Status);
        }

        private void EndLobby(string status)
        {
            if (lobbyRequestPending)
                cancelledLobbyRequest = true;
            foreach (RemotePeer remote in peers.Values)
            {
                SteamNetworkingSockets.CloseConnection(remote.Connection, 0, null, false);
                remote.Connected = false;
            }
            connectedPeers.Clear();
            peerById.Clear();
            peers.Clear();
            if (listener != HSteamListenSocket.Invalid)
                SteamNetworkingSockets.CloseListenSocket(listener);
            listener = default;
            if (HasLobby)
            {
                if (IsHost)
                {
                    if (SteamMatchmaking.GetLobbyOwner(lobby) == self)
                        SteamMatchmaking.SetLobbyJoinable(lobby, false);
                    SteamFriends.SetRichPresence("connect", null);
                }
                SteamMatchmaking.LeaveLobby(lobby);
            }
            lobby = default;
            owner = default;
            LobbyAccess = LobbyAccessMode.FriendsOnly;
            HasLobby = false;
            IsHost = false;
            IsBusy = lobbyRequestPending;
            Status = status;
        }

        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            if (!ownsApi)
                return;

            EndLobby(Status);
            publicLobbyList?.Dispose();
            lobbyCreated?.Dispose();
            lobbyEntered?.Dispose();
            inviteReceived?.Dispose();
            presenceJoinRequested?.Dispose();
            lobbyDataUpdated?.Dispose();
            lobbyMembersChanged?.Dispose();
            connectionChanged?.Dispose();
            steamConnected?.Dispose();
            steamDisconnected?.Dispose();
            overlayChanged?.Dispose();
            ownsApi = false;
            IsAvailable = false;
            OverlayActive = false;
            apiOwner = null;
            if (quitting || Application.isEditor)
                ShutdownApi();
        }
#else
        public ulong LobbyId => 0;
        public ulong LocalPeerId => 0;
        public bool OverlayAvailable => false;
        public string OverlayStatus => Status;
        public void Host(string worldName = null, LobbyAccessMode access = LobbyAccessMode.FriendsOnly) { }
        public void Join(ulong lobbyId) { }
        public void Invite() { }
        public void OpenOverlay() { }
        public void RefreshFriends() { }
        public void Leave() { }
        public bool Send(byte[] payload, bool reliable) => false;
        public bool SendTo(ulong peerId, byte[] payload, bool reliable) => false;
#endif
    }
}
