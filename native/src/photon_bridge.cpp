#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <ifaddrs.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <sys/socket.h>
#include <unistd.h>
#include <android/log.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <mutex>
#include <string>
#include <vector>

#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, "PhotonBridgeLAN", __VA_ARGS__)
#define LOGE(...) __android_log_print(ANDROID_LOG_ERROR, "PhotonBridgeLAN", __VA_ARGS__)

static constexpr uint16_t GAME_TCP_PORT = 27777;
static constexpr uint16_t DISC_UDP_PORT = 27778;

// Exact binary layout matching a.am (332 bytes) and a.aN (96 bytes)
#pragma pack(push, 1)
struct PlayerStruct {
    uint8_t name[160];       // EL @ 0
    uint8_t userId[80];      // El @ 160
    uint8_t customData[84];  // Em @ 240
    int32_t actorNr;         // EN @ 324
    uint8_t isMaster;        // En @ 328
    uint8_t isLocal;         // EO @ 329
    uint8_t isInactive;      // Eo @ 330
    uint8_t pad0;            // @ 331 -> 332
};

struct RoomStruct {
    uint8_t roomName[60];    // EP @ 0
    int32_t Ep;              // @ 60
    int32_t EQ;              // @ 64
    int32_t Eq;              // @ 68
    int32_t ER;              // @ 72
    int32_t Er;              // @ 76
    int32_t ES;              // @ 80
    int32_t Es;              // @ 84
    int32_t ET;              // @ 88
    uint8_t isOpen;          // Et @ 92
    uint8_t isVisible;       // EU @ 93
    uint8_t pad[2];          // @ 94 -> 96
};
#pragma pack(pop)

static_assert(offsetof(PlayerStruct, actorNr) == 324, "PlayerStruct actorNr offset");
static_assert(offsetof(PlayerStruct, isMaster) == 328, "PlayerStruct isMaster offset");
static_assert(offsetof(PlayerStruct, isLocal) == 329, "PlayerStruct isLocal offset");
static_assert(offsetof(PlayerStruct, isInactive) == 330, "PlayerStruct isInactive offset");
static_assert(sizeof(PlayerStruct) == 332, "PlayerStruct size");

static_assert(offsetof(RoomStruct, Ep) == 60, "RoomStruct Ep offset");
static_assert(offsetof(RoomStruct, ET) == 88, "RoomStruct ET offset");
static_assert(offsetof(RoomStruct, isOpen) == 92, "RoomStruct isOpen offset");
static_assert(offsetof(RoomStruct, isVisible) == 93, "RoomStruct isVisible offset");
static_assert(sizeof(RoomStruct) == 96, "RoomStruct size");

// al state enum from a/al.cs
enum PhotonState : int32_t {
    STATE_UNINIT = 0,               // Ed
    STATE_CONNECTING_NS = 1,        // EE
    STATE_CONNECTED_NS = 2,         // Ee
    STATE_CONNECTING_MASTER = 3,    // EF
    STATE_CONNECTED_MASTER = 4,     // Ef
    STATE_JOINING = 5,              // EG
    STATE_JOINED = 6,               // Eg
    STATE_LEAVING = 7,              // EH
    STATE_LEFT = 8,                 // Eh
    STATE_DISCONNECTING = 9,        // EI
    STATE_DISCONNECTED = 10         // Ei
};

using DebugLogCb = void (*)(const char* msg, int len);
using PingCb = void (*)(const char* region, int pingMs);
using RegionsCb = void (*)(const char** names, const int* nameLens, const char** addrs, const int* addrLens, int count);
using EventCb = void (*)(int senderActorNr, uint8_t eventCode, const uint8_t* data, int len);

enum WireMsgType : uint8_t {
    MSG_HELLO = 1,          // client -> host: PlayerStruct (name, userId, customData)
    MSG_WELCOME = 2,        // host -> client: int32 assignedActor + RoomStruct + uint8 count + PlayerStruct[count]
    MSG_PLAYER_UPDATE = 3,  // both: PlayerStruct
    MSG_ROOM_UPDATE = 4,    // host -> clients: RoomStruct
    MSG_PLAYER_JOIN = 5,    // host -> clients: int32 actorNr + PlayerStruct
    MSG_PLAYER_LEAVE = 6,   // host -> clients: int32 actorNr
    MSG_EVENT = 7           // both: int32 sender + int32 target + uint8 code + payload
};

static std::mutex g_target_ip_mtx;
static std::string g_target_ip;
static std::mutex g_status_mtx;
static std::string g_status_text = "Idle";

static void set_status(const std::string& s) {
    std::lock_guard<std::mutex> lk(g_status_mtx);
    g_status_text = s;
}

static void set_nonblocking(int fd) {
    int flags = fcntl(fd, F_GETFL, 0);
    if (flags >= 0) fcntl(fd, F_SETFL, flags | O_NONBLOCK);
    int nodelay = 1;
    setsockopt(fd, IPPROTO_TCP, TCP_NODELAY, &nodelay, sizeof(nodelay));
}

struct QueuedEvent {
    int32_t senderActor;
    uint8_t code;
    std::vector<uint8_t> payload;
};

struct ClientConn {
    int fd = -1;
    int32_t actorNr = -1;
    bool welcomed = false;
    std::vector<uint8_t> rxBuf;
    std::vector<uint8_t> txBuf;
};

struct BridgeInstance {
    DebugLogCb cbLog = nullptr;
    DebugLogCb cbDebug = nullptr;
    PingCb cbPing = nullptr;
    RegionsCb cbRegions = nullptr;
    EventCb cbEvent = nullptr;

    std::atomic<int32_t> state{STATE_DISCONNECTED};
    int32_t lastJoinError = 0;

    std::mutex mtx;
    PlayerStruct localPlayer{};
    RoomStruct room{};
    std::vector<PlayerStruct> players; // max 4

    bool isHost = false;
    bool pendingRegions = false;
    std::vector<std::string> pendingPings;

    int listenFd = -1;
    int udpDiscFd = -1;
    int clientFd = -1;
    std::vector<uint8_t> clientRxBuf;
    std::vector<uint8_t> clientTxBuf;

    int32_t nextActorNr = 2;
    std::vector<ClientConn> clients;
    std::vector<QueuedEvent> pendingEvents;

    void copyStr(uint8_t* dst, size_t maxLen, const char* src) {
        std::memset(dst, 0, maxLen);
        if (!src) return;
        size_t n = std::strlen(src);
        if (n >= maxLen) n = maxLen - 1;
        std::memcpy(dst, src, n);
    }

    void closeNetworkLocked() {
        if (listenFd >= 0) { close(listenFd); listenFd = -1; }
        if (udpDiscFd >= 0) { close(udpDiscFd); udpDiscFd = -1; }
        if (clientFd >= 0) { close(clientFd); clientFd = -1; }
        for (auto& c : clients) {
            if (c.fd >= 0) close(c.fd);
        }
        clients.clear();
        clientRxBuf.clear();
        clientTxBuf.clear();
        players.clear();
        isHost = false;
        nextActorNr = 2;
    }

    static void appendPacket(std::vector<uint8_t>& tx, uint8_t type, const void* data, size_t len) {
        uint32_t total = static_cast<uint32_t>(1 + len);
        uint8_t hdr[5];
        std::memcpy(hdr, &total, 4);
        hdr[4] = type;
        tx.insert(tx.end(), hdr, hdr + 5);
        if (len > 0 && data) {
            const uint8_t* p = static_cast<const uint8_t*>(data);
            tx.insert(tx.end(), p, p + len);
        }
    }

    static void flushTx(int fd, std::vector<uint8_t>& tx, bool& dead) {
        while (!tx.empty()) {
            ssize_t w = send(fd, tx.data(), tx.size(), MSG_NOSIGNAL);
            if (w > 0) {
                tx.erase(tx.begin(), tx.begin() + w);
            } else if (w < 0 && (errno == EAGAIN || errno == EWOULDBLOCK)) {
                break;
            } else {
                dead = true;
                break;
            }
        }
    }

    static bool readAvailable(int fd, std::vector<uint8_t>& rx, bool& dead) {
        uint8_t tmp[8192];
        bool gotData = false;
        while (true) {
            ssize_t r = recv(fd, tmp, sizeof(tmp), 0);
            if (r > 0) {
                rx.insert(rx.end(), tmp, tmp + r);
                gotData = true;
            } else if (r == 0) {
                dead = true;
                break;
            } else {
                if (errno == EAGAIN || errno == EWOULDBLOCK) break;
                dead = true;
                break;
            }
        }
        return gotData;
    }

    void broadcastToClientsLocked(uint8_t type, const void* data, size_t len, int32_t excludeActor = -1) {
        for (auto& c : clients) {
            if (c.welcomed && c.actorNr != excludeActor) {
                appendPacket(c.txBuf, type, data, len);
            }
        }
    }

    std::string discoverLanHostIp() {
        int ufd = socket(AF_INET, SOCK_DGRAM, 0);
        if (ufd < 0) return "";
        int bc = 1;
        setsockopt(ufd, SOL_SOCKET, SO_BROADCAST, &bc, sizeof(bc));
        struct timeval tv{};
        tv.tv_sec = 0;
        tv.tv_usec = 450000;
        setsockopt(ufd, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));

        const char* probe = "UNRAILED_DISCOVER";
        size_t probeLen = std::strlen(probe);

        // Send UDP broadcast on every active IPv4 interface subnet + global 255.255.255.255
        // (essential on Android when mobile data or external VPN like Tailscale/tun is active alongside Wi-Fi)
        struct ifaddrs* ifaList = nullptr;
        if (getifaddrs(&ifaList) == 0 && ifaList) {
            for (struct ifaddrs* it = ifaList; it; it = it->ifa_next) {
                if (!it->ifa_addr || it->ifa_addr->sa_family != AF_INET) continue;
                if (!it->ifa_netmask || it->ifa_netmask->sa_family != AF_INET) continue;
                auto* ip = reinterpret_cast<sockaddr_in*>(it->ifa_addr);
                auto* mask = reinterpret_cast<sockaddr_in*>(it->ifa_netmask);
                uint32_t ipHost = ntohl(ip->sin_addr.s_addr);
                uint32_t maskHost = ntohl(mask->sin_addr.s_addr);
                if (ipHost == 0 || (ipHost >> 24) == 127) continue;
                if (maskHost == 0 || maskHost == 0xFFFFFFFFu) continue;
                sockaddr_in bcast{};
                bcast.sin_family = AF_INET;
                bcast.sin_port = htons(DISC_UDP_PORT);
                bcast.sin_addr.s_addr = htonl((ipHost & maskHost) | (~maskHost));
                sendto(ufd, probe, probeLen, 0, reinterpret_cast<sockaddr*>(&bcast), sizeof(bcast));
            }
            freeifaddrs(ifaList);
        }

        sockaddr_in dst{};
        dst.sin_family = AF_INET;
        dst.sin_port = htons(DISC_UDP_PORT);
        dst.sin_addr.s_addr = INADDR_BROADCAST;
        sendto(ufd, probe, probeLen, 0, reinterpret_cast<sockaddr*>(&dst), sizeof(dst));

        char buf[256];
        sockaddr_in src{};
        socklen_t slen = sizeof(src);
        ssize_t n = recvfrom(ufd, buf, sizeof(buf) - 1, 0, reinterpret_cast<sockaddr*>(&src), &slen);
        close(ufd);
        if (n > 0) {
            buf[n] = '\0';
            if (std::strncmp(buf, "UNRAILED_ROOM:", 14) == 0) {
                char ipStr[INET_ADDRSTRLEN]{};
                inet_ntop(AF_INET, &src.sin_addr, ipStr, sizeof(ipStr));
                LOGI("Discovered LAN host at %s (%s)", ipStr, buf);
                return std::string(ipStr);
            }
        }
        return "";
    }

    void handleHostPacketLocked(ClientConn& cl, uint8_t type, const uint8_t* body, size_t bodyLen) {
        if (type == MSG_HELLO && bodyLen >= sizeof(PlayerStruct)) {
            PlayerStruct p{};
            std::memcpy(&p, body, sizeof(PlayerStruct));
            cl.actorNr = nextActorNr++;
            cl.welcomed = true;
            p.actorNr = cl.actorNr;
            p.isMaster = 0;
            p.isLocal = 0;
            p.isInactive = 0;
            players.push_back(p);
            room.Ep = 1;
            room.EQ = static_cast<int32_t>(players.size());
            room.ES = 4;

            // Send WELCOME to joining client
            std::vector<uint8_t> wbuf;
            wbuf.resize(4 + sizeof(RoomStruct) + 1 + players.size() * sizeof(PlayerStruct));
            uint8_t* ptr = wbuf.data();
            std::memcpy(ptr, &cl.actorNr, 4); ptr += 4;
            std::memcpy(ptr, &room, sizeof(RoomStruct)); ptr += sizeof(RoomStruct);
            *ptr++ = static_cast<uint8_t>(players.size());
            for (const auto& pl : players) {
                std::memcpy(ptr, &pl, sizeof(PlayerStruct));
                ptr += sizeof(PlayerStruct);
            }
            appendPacket(cl.txBuf, MSG_WELCOME, wbuf.data(), wbuf.size());

            // Notify other clients + host local queue of player join
            std::vector<uint8_t> jbuf(4 + sizeof(PlayerStruct));
            std::memcpy(jbuf.data(), &cl.actorNr, 4);
            std::memcpy(jbuf.data() + 4, &p, sizeof(PlayerStruct));
            broadcastToClientsLocked(MSG_PLAYER_JOIN, jbuf.data(), jbuf.size(), cl.actorNr);
            pendingEvents.push_back({cl.actorNr, 255, {}});
            set_status("Hosting (" + std::to_string(players.size()) + " players)");
            LOGI("Host accepted client actorNr=%d (%s)", cl.actorNr, p.name);
        } else if (type == MSG_PLAYER_UPDATE && bodyLen >= sizeof(PlayerStruct) && cl.welcomed) {
            PlayerStruct p{};
            std::memcpy(&p, body, sizeof(PlayerStruct));
            p.actorNr = cl.actorNr;
            p.isMaster = 0;
            p.isLocal = 0;
            for (auto& existing : players) {
                if (existing.actorNr == cl.actorNr) {
                    existing = p;
                    break;
                }
            }
            broadcastToClientsLocked(MSG_PLAYER_UPDATE, &p, sizeof(PlayerStruct), cl.actorNr);
        } else if (type == MSG_EVENT && bodyLen >= 9 && cl.welcomed) {
            int32_t sender = cl.actorNr;
            int32_t target = 0;
            std::memcpy(&target, body + 4, 4);
            uint8_t code = body[8];
            const uint8_t* payload = body + 9;
            size_t plen = bodyLen - 9;

            std::vector<uint8_t> relay(9 + plen);
            std::memcpy(relay.data(), &sender, 4);
            std::memcpy(relay.data() + 4, &target, 4);
            relay[8] = code;
            if (plen > 0) std::memcpy(relay.data() + 9, payload, plen);

            if (target == -1 || target == 1) {
                pendingEvents.push_back({sender, code, std::vector<uint8_t>(payload, payload + plen)});
            }
            if (target == -1) {
                broadcastToClientsLocked(MSG_EVENT, relay.data(), relay.size(), sender);
            } else if (target > 1) {
                for (auto& dst : clients) {
                    if (dst.welcomed && dst.actorNr == target) {
                        appendPacket(dst.txBuf, MSG_EVENT, relay.data(), relay.size());
                    }
                }
            }
        }
    }

    void handleClientPacketLocked(uint8_t type, const uint8_t* body, size_t bodyLen) {
        if (type == MSG_WELCOME && bodyLen >= 4 + sizeof(RoomStruct) + 1) {
            const uint8_t* ptr = body;
            int32_t myActor = 0;
            std::memcpy(&myActor, ptr, 4); ptr += 4;
            std::memcpy(&room, ptr, sizeof(RoomStruct)); ptr += sizeof(RoomStruct);
            uint8_t count = *ptr++;
            players.clear();
            for (uint8_t i = 0; i < count && (size_t)(ptr - body) + sizeof(PlayerStruct) <= bodyLen; ++i) {
                PlayerStruct p{};
                std::memcpy(&p, ptr, sizeof(PlayerStruct));
                ptr += sizeof(PlayerStruct);
                p.isLocal = (p.actorNr == myActor) ? 0xFF : 0x00;
                if (p.actorNr == myActor) {
                    localPlayer = p;
                }
                players.push_back(p);
            }
            state.store(STATE_JOINED);
            pendingEvents.push_back({myActor, 255, {}});
            set_status("Connected (" + std::to_string(players.size()) + " players)");
            LOGI("Client welded into room as actorNr=%d (%u players)", myActor, count);
        } else if (type == MSG_PLAYER_JOIN && bodyLen >= 4 + sizeof(PlayerStruct)) {
            int32_t actor = 0;
            std::memcpy(&actor, body, 4);
            PlayerStruct p{};
            std::memcpy(&p, body + 4, sizeof(PlayerStruct));
            p.isLocal = (actor == localPlayer.actorNr) ? 0xFF : 0x00;
            bool found = false;
            for (auto& pl : players) {
                if (pl.actorNr == actor) { pl = p; found = true; break; }
            }
            if (!found) players.push_back(p);
            pendingEvents.push_back({actor, 255, {}});
        } else if (type == MSG_PLAYER_LEAVE && bodyLen >= 4) {
            int32_t actor = 0;
            std::memcpy(&actor, body, 4);
            players.erase(std::remove_if(players.begin(), players.end(),
                [actor](const PlayerStruct& pl) { return pl.actorNr == actor; }), players.end());
            pendingEvents.push_back({actor, 254, {}});
        } else if (type == MSG_PLAYER_UPDATE && bodyLen >= sizeof(PlayerStruct)) {
            PlayerStruct p{};
            std::memcpy(&p, body, sizeof(PlayerStruct));
            p.isLocal = (p.actorNr == localPlayer.actorNr) ? 0xFF : 0x00;
            for (auto& pl : players) {
                if (pl.actorNr == p.actorNr) { pl = p; break; }
            }
        } else if (type == MSG_ROOM_UPDATE && bodyLen >= sizeof(RoomStruct)) {
            std::memcpy(&room, body, sizeof(RoomStruct));
        } else if (type == MSG_EVENT && bodyLen >= 9) {
            int32_t sender = 0;
            std::memcpy(&sender, body, 4);
            uint8_t code = body[8];
            const uint8_t* payload = body + 9;
            size_t plen = bodyLen - 9;
            pendingEvents.push_back({sender, code, std::vector<uint8_t>(payload, payload + plen)});
        }
    }

    template <typename Fn>
    static void drainPackets(std::vector<uint8_t>& rx, Fn&& onPacket) {
        size_t pos = 0;
        while (pos + 4 <= rx.size()) {
            uint32_t len = 0;
            std::memcpy(&len, rx.data() + pos, 4);
            if (len == 0 || len > 16 * 1024 * 1024) {
                rx.clear();
                return;
            }
            if (pos + 4 + len > rx.size()) break;
            uint8_t type = rx[pos + 4];
            onPacket(type, rx.data() + pos + 5, len - 1);
            pos += 4 + len;
        }
        if (pos > 0) rx.erase(rx.begin(), rx.begin() + pos);
    }
};

extern "C" {

__attribute__((visibility("default")))
void unrailed_photon_set_target_ip(const char* ip) {
    std::lock_guard<std::mutex> lk(g_target_ip_mtx);
    g_target_ip = ip ? ip : "";
    LOGI("Target host IP set to '%s'", g_target_ip.c_str());
}

__attribute__((visibility("default")))
int unrailed_photon_get_status(char* buf, int bufLen) {
    std::lock_guard<std::mutex> lk(g_status_mtx);
    if (!buf || bufLen <= 0) return 0;
    std::snprintf(buf, bufLen, "%s", g_status_text.c_str());
    return static_cast<int>(std::strlen(buf));
}

__attribute__((visibility("default")))
void* init(const char* appId, const char* version, DebugLogCb cb1, DebugLogCb cb2, PingCb cbPing, RegionsCb cbRegions, EventCb cbEvent) {
    auto* inst = new BridgeInstance();
    inst->cbLog = cb1;
    inst->cbDebug = cb2;
    inst->cbPing = cbPing;
    inst->cbRegions = cbRegions;
    inst->cbEvent = cbEvent;
    inst->state.store(STATE_DISCONNECTED);
    set_status("Initialized");
    LOGI("init appId=%s version=%s", appId ? appId : "", version ? version : "");
    return inst;
}

__attribute__((visibility("default")))
void pingRegion(void* h, const char* regionIp) {
    if (!h || !regionIp) return;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->pendingPings.emplace_back(regionIp);
}

__attribute__((visibility("default")))
void dispose(void* h) {
    if (!h) return;
    auto* inst = static_cast<BridgeInstance*>(h);
    {
        std::lock_guard<std::mutex> lk(inst->mtx);
        inst->closeNetworkLocked();
    }
    delete inst;
    set_status("Disposed");
}

__attribute__((visibility("default")))
void disconnect(void* h) {
    if (!h) return;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->closeNetworkLocked();
    inst->state.store(STATE_DISCONNECTED);
    set_status("Disconnected");
}

__attribute__((visibility("default")))
bool connectToNameServer(void* h, const char* appId, const char* nsAddr, const char* nick, int authMode, const char* userId, const char* token) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->copyStr(inst->localPlayer.name, sizeof(inst->localPlayer.name), nick);
    inst->copyStr(inst->localPlayer.userId, sizeof(inst->localPlayer.userId), userId);
    inst->pendingRegions = true;
    inst->state.store(STATE_CONNECTED_NS);
    set_status("Connected to LAN NameServer");
    LOGI("connectToNameServer nick=%s userId=%s", nick ? nick : "", userId ? userId : "");
    return true;
}

__attribute__((visibility("default")))
bool connectToRegionMaster(void* h, const char* appId, const char* region, const char* masterAddr, const char* nick, int authMode, const char* userId, const char* token) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->copyStr(inst->localPlayer.name, sizeof(inst->localPlayer.name), nick);
    inst->copyStr(inst->localPlayer.userId, sizeof(inst->localPlayer.userId), userId);
    inst->state.store(STATE_CONNECTED_MASTER);
    set_status("Ready (LAN)");
    return true;
}

__attribute__((visibility("default")))
int32_t getState(void* h) {
    if (!h) return STATE_DISCONNECTED;
    return static_cast<BridgeInstance*>(h)->state.load();
}

__attribute__((visibility("default")))
int32_t getLastJoinError(void* h) {
    if (!h) return 0;
    return static_cast<BridgeInstance*>(h)->lastJoinError;
}

__attribute__((visibility("default")))
void service(void* h) {
    if (!h) return;
    auto* inst = static_cast<BridgeInstance*>(h);

    bool emitRegions = false;
    std::vector<std::string> emitPings;
    std::vector<QueuedEvent> emitEvents;

    {
        std::lock_guard<std::mutex> lk(inst->mtx);

        if (inst->pendingRegions) {
            inst->pendingRegions = false;
            emitRegions = true;
        }
        if (!inst->pendingPings.empty()) {
            emitPings.swap(inst->pendingPings);
        }

        if (inst->isHost && inst->listenFd >= 0) {
            // Answer UDP LAN discovery probes
            if (inst->udpDiscFd >= 0) {
                char ubuf[128];
                sockaddr_in src{};
                socklen_t slen = sizeof(src);
                ssize_t un = recvfrom(inst->udpDiscFd, ubuf, sizeof(ubuf) - 1, 0, reinterpret_cast<sockaddr*>(&src), &slen);
                if (un > 0) {
                    ubuf[un] = '\0';
                    if (std::strncmp(ubuf, "UNRAILED_DISCOVER", 17) == 0) {
                        char resp[128];
                        std::snprintf(resp, sizeof(resp), "UNRAILED_ROOM:%s:%u",
                            reinterpret_cast<const char*>(inst->room.roomName), GAME_TCP_PORT);
                        sendto(inst->udpDiscFd, resp, std::strlen(resp), 0, reinterpret_cast<sockaddr*>(&src), slen);
                    }
                }
            }

            // Accept new TCP clients
            while (inst->players.size() + inst->clients.size() < 8) {
                sockaddr_in cliAddr{};
                socklen_t clen = sizeof(cliAddr);
                int cfd = accept(inst->listenFd, reinterpret_cast<sockaddr*>(&cliAddr), &clen);
                if (cfd < 0) break;
                set_nonblocking(cfd);
                ClientConn cc;
                cc.fd = cfd;
                inst->clients.push_back(std::move(cc));
                LOGI("Accepted TCP client fd=%d", cfd);
            }

            // Pump client sockets
            for (size_t i = 0; i < inst->clients.size(); ) {
                auto& cl = inst->clients[i];
                bool dead = false;
                if (inst->readAvailable(cl.fd, cl.rxBuf, dead)) {
                    inst->drainPackets(cl.rxBuf, [&](uint8_t t, const uint8_t* b, size_t l) {
                        inst->handleHostPacketLocked(cl, t, b, l);
                    });
                }
                inst->flushTx(cl.fd, cl.txBuf, dead);
                if (dead) {
                    int32_t leftActor = cl.actorNr;
                    bool wasWelcomed = cl.welcomed;
                    close(cl.fd);
                    inst->clients.erase(inst->clients.begin() + i);
                    if (wasWelcomed && leftActor > 1) {
                        inst->players.erase(std::remove_if(inst->players.begin(), inst->players.end(),
                            [leftActor](const PlayerStruct& pl) { return pl.actorNr == leftActor; }), inst->players.end());
                        inst->room.Ep = 1;
                        inst->room.EQ = static_cast<int32_t>(inst->players.size());
                        inst->room.ES = 4;
                        inst->broadcastToClientsLocked(MSG_PLAYER_LEAVE, &leftActor, 4);
                        inst->pendingEvents.push_back({leftActor, 254, {}});
                        set_status("Hosting (" + std::to_string(inst->players.size()) + " players)");
                    }
                } else {
                    ++i;
                }
            }
        } else if (!inst->isHost && inst->clientFd >= 0) {
            bool dead = false;
            if (inst->readAvailable(inst->clientFd, inst->clientRxBuf, dead)) {
                inst->drainPackets(inst->clientRxBuf, [&](uint8_t t, const uint8_t* b, size_t l) {
                    inst->handleClientPacketLocked(t, b, l);
                });
            }
            inst->flushTx(inst->clientFd, inst->clientTxBuf, dead);
            if (dead) {
                LOGE("Disconnected from host TCP");
                inst->closeNetworkLocked();
                inst->state.store(STATE_DISCONNECTED);
                set_status("Host disconnected");
            }
        }

        if (!inst->pendingEvents.empty()) {
            emitEvents.swap(inst->pendingEvents);
        }
    }

    if (emitRegions && inst->cbRegions) {
        const char* rName = "eu";
        const int rNameLen = 2;
        const char* rAddr = "127.0.0.1:27777";
        const int rAddrLen = 15;
        inst->cbRegions(&rName, &rNameLen, &rAddr, &rAddrLen, 1);
    }
    if (inst->cbPing) {
        for (const auto& ip : emitPings) {
            inst->cbPing(ip.c_str(), 1);
        }
    }
    if (inst->cbEvent) {
        for (const auto& ev : emitEvents) {
            inst->cbEvent(ev.senderActor, ev.code, ev.payload.empty() ? nullptr : ev.payload.data(), static_cast<int>(ev.payload.size()));
        }
    }
}

__attribute__((visibility("default")))
bool opJoinOrCreateRoom(void* h, const char* roomName, bool isOpen, int32_t maxPlayers, int32_t p4, int32_t p5, int32_t p6) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->closeNetworkLocked();

    int lfd = socket(AF_INET, SOCK_STREAM, 0);
    if (lfd < 0) return false;
    int reuse = 1;
    setsockopt(lfd, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof(reuse));
    sockaddr_in addr{};
    addr.sin_family = AF_INET;
    addr.sin_addr.s_addr = INADDR_ANY;
    addr.sin_port = htons(GAME_TCP_PORT);
    if (bind(lfd, reinterpret_cast<sockaddr*>(&addr), sizeof(addr)) < 0 || listen(lfd, 8) < 0) {
        LOGE("Host bind/listen failed errno=%d", errno);
        close(lfd);
        inst->lastJoinError = 1;
        return false;
    }
    set_nonblocking(lfd);
    inst->listenFd = lfd;

    int ufd = socket(AF_INET, SOCK_DGRAM, 0);
    if (ufd >= 0) {
        setsockopt(ufd, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof(reuse));
        int bc = 1;
        setsockopt(ufd, SOL_SOCKET, SO_BROADCAST, &bc, sizeof(bc));
        sockaddr_in uaddr{};
        uaddr.sin_family = AF_INET;
        uaddr.sin_addr.s_addr = INADDR_ANY;
        uaddr.sin_port = htons(DISC_UDP_PORT);
        if (bind(ufd, reinterpret_cast<sockaddr*>(&uaddr), sizeof(uaddr)) == 0) {
            set_nonblocking(ufd);
            inst->udpDiscFd = ufd;
        } else {
            close(ufd);
        }
    }

    inst->isHost = true;
    std::memset(&inst->room, 0, sizeof(inst->room));
    inst->copyStr(inst->room.roomName, sizeof(inst->room.roomName), roomName);
    inst->room.Ep = 1;
    inst->room.EQ = 1;
    inst->room.Eq = maxPlayers;
    inst->room.ER = p4;
    inst->room.Er = p5;
    inst->room.ES = 4;
    inst->room.Es = p6;
    inst->room.ET = 1;
    inst->room.isOpen = 0xFF;
    inst->room.isVisible = isOpen ? 0xFF : 0x00;

    inst->localPlayer.actorNr = 1;
    inst->localPlayer.isMaster = 0xFF;
    inst->localPlayer.isLocal = 0xFF;
    inst->localPlayer.isInactive = 0x00;
    inst->players.push_back(inst->localPlayer);

    inst->state.store(STATE_JOINED);
    inst->pendingEvents.push_back({1, 255, {}});
    set_status("Hosting room " + std::string(roomName ? roomName : ""));
    LOGI("Hosting room '%s' on TCP:%u UDP:%u", roomName ? roomName : "", GAME_TCP_PORT, DISC_UDP_PORT);
    return true;
}

static bool connectToHostInternal(BridgeInstance* inst, const char* roomName) {
    std::string targetIp;
    {
        std::lock_guard<std::mutex> tlk(g_target_ip_mtx);
        targetIp = g_target_ip;
    }
    if (targetIp.empty() && roomName && roomName[0]) {
        in_addr tmp{};
        if (inet_pton(AF_INET, roomName, &tmp) == 1) {
            targetIp = roomName;
        }
    }
    if (targetIp.empty()) {
        const char* envIp = std::getenv("UNRAILED_LAN_HOST");
        if (envIp && envIp[0]) targetIp = envIp;
    }
    if (targetIp.empty()) {
        targetIp = inst->discoverLanHostIp();
    }
    if (targetIp.empty()) {
        LOGE("No host IP set and LAN UDP discovery found nothing");
        inst->lastJoinError = 32758; // GameDoesNotExist
        set_status("Host not found (enter Host IP in LAN menu)");
        return false;
    }

    int cfd = socket(AF_INET, SOCK_STREAM, 0);
    if (cfd < 0) return false;
    sockaddr_in srv{};
    srv.sin_family = AF_INET;
    srv.sin_port = htons(GAME_TCP_PORT);
    if (inet_pton(AF_INET, targetIp.c_str(), &srv.sin_addr) != 1) {
        close(cfd);
        inst->lastJoinError = 32758;
        set_status("Invalid Host IP: " + targetIp);
        return false;
    }

    struct timeval tv{};
    tv.tv_sec = 3;
    setsockopt(cfd, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof(tv));
    if (connect(cfd, reinterpret_cast<sockaddr*>(&srv), sizeof(srv)) < 0) {
        LOGE("TCP connect to %s:%u failed errno=%d", targetIp.c_str(), GAME_TCP_PORT, errno);
        close(cfd);
        inst->lastJoinError = 32758;
        set_status("Connect failed: " + targetIp);
        return false;
    }
    set_nonblocking(cfd);
    inst->clientFd = cfd;
    inst->isHost = false;
    inst->state.store(STATE_JOINING);
    inst->appendPacket(inst->clientTxBuf, MSG_HELLO, &inst->localPlayer, sizeof(PlayerStruct));
    set_status("Joining " + targetIp + "...");
    LOGI("Connected TCP to %s:%u, sent HELLO", targetIp.c_str(), GAME_TCP_PORT);
    return true;
}

__attribute__((visibility("default")))
bool opJoinRoom(void* h, const char* roomName) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->closeNetworkLocked();
    return connectToHostInternal(inst, roomName);
}

__attribute__((visibility("default")))
bool opJoinRandomRoom(void* h, const char* filter) {
    return opJoinRoom(h, "random");
}

__attribute__((visibility("default")))
bool setRoomSettings(void* h, const char* name, bool isOpen, bool isVisible, int32_t p4, int32_t p5, int32_t p6, int32_t p7, int32_t p8) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->copyStr(inst->room.roomName, sizeof(inst->room.roomName), name);
    inst->room.isOpen = isOpen ? 0xFF : 0x00;
    inst->room.isVisible = isVisible ? 0xFF : 0x00;
    inst->room.Eq = p4;
    inst->room.ER = p5;
    inst->room.Er = p6;
    inst->room.Es = p7;
    inst->room.ET = p8;
    inst->room.ES = 4;
    if (inst->isHost) {
        inst->broadcastToClientsLocked(MSG_ROOM_UPDATE, &inst->room, sizeof(RoomStruct));
    }
    return true;
}

__attribute__((visibility("default")))
bool setRoomPlayerCountAndScore(void* h, int32_t count, int32_t score) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->room.Eq = count;
    inst->room.EQ = static_cast<int32_t>(inst->players.size());
    inst->room.ES = 4;
    if (inst->isHost) {
        inst->broadcastToClientsLocked(MSG_ROOM_UPDATE, &inst->room, sizeof(RoomStruct));
    }
    return true;
}

__attribute__((visibility("default")))
bool opLeaveRoom(void* h) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    inst->closeNetworkLocked();
    inst->state.store(STATE_CONNECTED_MASTER);
    set_status("Left room");
    return true;
}

__attribute__((visibility("default")))
int32_t getIdInRoom(void* h) {
    if (!h) return -1;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    if (inst->state.load() != STATE_JOINED) return -1;
    return inst->localPlayer.actorNr;
}

__attribute__((visibility("default")))
bool opRaiseEvent(void* h, uint8_t eventCode, const uint8_t* data, int32_t len, bool reliable, int32_t targetActorNr) {
    if (!h) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    if (inst->state.load() != STATE_JOINED) return false;
    if (len < 0) len = 0;

    int32_t sender = inst->localPlayer.actorNr;
    std::vector<uint8_t> pkt(9 + len);
    std::memcpy(pkt.data(), &sender, 4);
    std::memcpy(pkt.data() + 4, &targetActorNr, 4);
    pkt[8] = eventCode;
    if (len > 0 && data) std::memcpy(pkt.data() + 9, data, len);

    if (inst->isHost) {
        if (targetActorNr == -1) {
            inst->broadcastToClientsLocked(MSG_EVENT, pkt.data(), pkt.size(), sender);
        } else if (targetActorNr > 1) {
            for (auto& c : inst->clients) {
                if (c.welcomed && c.actorNr == targetActorNr) {
                    inst->appendPacket(c.txBuf, MSG_EVENT, pkt.data(), pkt.size());
                }
            }
        }
    } else if (inst->clientFd >= 0) {
        inst->appendPacket(inst->clientTxBuf, MSG_EVENT, pkt.data(), pkt.size());
    }
    return true;
}

__attribute__((visibility("default")))
void setLocalPlayerData(void* h, const uint8_t* data, int32_t len) {
    if (!h || !data) return;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    std::memset(inst->localPlayer.customData, 0, sizeof(inst->localPlayer.customData));
    int32_t copyLen = std::min<int32_t>(len, sizeof(inst->localPlayer.customData));
    std::memcpy(inst->localPlayer.customData, data, copyLen);
    for (auto& pl : inst->players) {
        if (pl.actorNr == inst->localPlayer.actorNr) {
            pl = inst->localPlayer;
            break;
        }
    }
    if (inst->isHost) {
        inst->broadcastToClientsLocked(MSG_PLAYER_UPDATE, &inst->localPlayer, sizeof(PlayerStruct));
    } else if (inst->clientFd >= 0) {
        inst->appendPacket(inst->clientTxBuf, MSG_PLAYER_UPDATE, &inst->localPlayer, sizeof(PlayerStruct));
    }
}

__attribute__((visibility("default")))
void getLocalPlayer(void* h, PlayerStruct* outPlayer) {
    if (!h || !outPlayer) return;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    *outPlayer = inst->localPlayer;
}

__attribute__((visibility("default")))
int32_t getPlayersInRoom(void* h, PlayerStruct* p1, PlayerStruct* p2, PlayerStruct* p3, PlayerStruct* p4) {
    if (!h) return 0;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    PlayerStruct* dsts[4] = {p1, p2, p3, p4};
    int32_t count = std::min<int32_t>(4, static_cast<int32_t>(inst->players.size()));
    for (int32_t i = 0; i < count; ++i) {
        if (dsts[i]) *dsts[i] = inst->players[i];
    }
    return count;
}

__attribute__((visibility("default")))
bool getCurrentRoom(void* h, RoomStruct* outRoom) {
    if (!h || !outRoom) return false;
    auto* inst = static_cast<BridgeInstance*>(h);
    std::lock_guard<std::mutex> lk(inst->mtx);
    *outRoom = inst->room;
    return inst->state.load() == STATE_JOINED;
}

} // extern "C"
