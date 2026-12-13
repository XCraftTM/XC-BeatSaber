#include "xc/multiplayer/multiplayer_session.hpp"

#include <algorithm>
#include <cctype>
#include <chrono>
#include <sstream>
#include <utility>

#include "xc/core/config.hpp"

namespace xc::multiplayer {

void RoomSnapshot::selectMap(const xc::protocol::LevelSelection& level) {
    ++selectionRevision;
    selection = level;
    for (auto& player : players) player.mapAvailability = xc::protocol::MapAvailability::Unknown;
    downloadPercent.clear();
}

std::string RoomSnapshot::selectionKey() const {
    if (!inRoom || !selection) return {};
    std::ostringstream key;
    key << roomCode << "|" << selectionRevision << "|" << selection->level.levelId << "|"
        << selection->level.characteristic << "|" << static_cast<int>(selection->level.difficulty)
        << "|" << static_cast<uint32_t>(selection->modifiers) << "|" << static_cast<int>(selection->songSpeed);
    return key.str();
}

bool RoomSnapshot::shouldDownloadNow() const noexcept {
    return inRoom && selection && (startStage == xc::protocol::StartStage::WaitingForMaps ||
        phase == xc::protocol::RoomPhase::Loading || phase == xc::protocol::RoomPhase::Playing);
}

void RoomSnapshot::receiveScore(const xc::protocol::PlayerScorePacket& score) {
    liveScores[score.playerId] = score.score;
    if (awaitingRoster && phase == xc::protocol::RoomPhase::Playing && findPlayer(score.playerId) &&
        std::find(currentParticipants.begin(), currentParticipants.end(), score.playerId) == currentParticipants.end()) {
        currentParticipants.push_back(score.playerId);
    }
}

bool RoomSnapshot::admitsLocalPlayer(const xc::protocol::LevelStartPacket& start) const noexcept {
    return inRoom && std::find(start.participantIds.begin(), start.participantIds.end(), localPlayerId)
        != start.participantIds.end();
}

namespace {

std::string normalizeRoomCode(std::string code) {
    auto notSpace = [](unsigned char ch) { return !std::isspace(ch); };
    code.erase(code.begin(), std::find_if(code.begin(), code.end(), notSpace));
    code.erase(std::find_if(code.rbegin(), code.rend(), notSpace).base(), code.end());
    for (char& ch : code) {
        ch = static_cast<char>(std::toupper(static_cast<unsigned char>(ch)));
    }
    return code;
}

std::string truncateString(const std::string& s, size_t maxLen) {
    return s.size() <= maxLen ? s : s.substr(0, maxLen);
}

const char* errorCodeName(xc::protocol::ErrorCode code) noexcept {
    using xc::protocol::ErrorCode;
    switch (code) {
        case ErrorCode::Unknown: return "Unknown";
        case ErrorCode::IncompatibleProtocol: return "IncompatibleProtocol";
        case ErrorCode::HandshakeRequired: return "HandshakeRequired";
        case ErrorCode::InvalidPacket: return "InvalidPacket";
        case ErrorCode::RateLimited: return "RateLimited";
        case ErrorCode::ServerFull: return "ServerFull";
        case ErrorCode::RoomNotFound: return "RoomNotFound";
        case ErrorCode::RoomFull: return "RoomFull";
        case ErrorCode::NotHost: return "NotHost";
        case ErrorCode::NotInRoom: return "NotInRoom";
        case ErrorCode::AlreadyInRoom: return "AlreadyInRoom";
        case ErrorCode::InvalidState: return "InvalidState";
        case ErrorCode::MapNotReady: return "MapNotReady";
        case ErrorCode::NotAllReady: return "NotAllReady";
        case ErrorCode::PlayerNotFound: return "PlayerNotFound";
        case ErrorCode::Kicked: return "Kicked";
        case ErrorCode::NoLevelSelected: return "NoLevelSelected";
        case ErrorCode::RoundCancelled: return "RoundCancelled";
        case ErrorCode::ForbiddenMods: return "ForbiddenMods";
        case ErrorCode::Replaced: return "Replaced";
        case ErrorCode::Banned: return "Banned";
        case ErrorCode::Timeout: return "Timeout";
    }
    return "Error";
}

bool isBlankText(const std::string& s) noexcept {
    for (unsigned char c : s) {
        if (!std::isspace(c)) return false;
    }
    return true;
}

bool isTerminalErrorCode(xc::protocol::ErrorCode code) noexcept {
    using xc::protocol::ErrorCode;
    return code == ErrorCode::Kicked ||
           code == ErrorCode::Banned ||
           code == ErrorCode::Timeout ||
           code == ErrorCode::RoomNotFound ||
           code == ErrorCode::RoomFull ||
           code == ErrorCode::Replaced;
}

std::pair<std::string, std::string> formatDisconnectNotice(xc::protocol::ErrorCode code,
                                                           const std::string& rawMessage) {
    using xc::protocol::ErrorCode;
    switch (code) {
        case ErrorCode::Kicked:
            return {"Kicked by Host", "You were kicked from the lobby by the host."};
        case ErrorCode::Banned:
            return {"Banned by Host", "You were banned from this lobby by the host."};
        case ErrorCode::Timeout:
            return {"Connection Timed Out",
                    isBlankText(rawMessage)
                        ? "Lost connection to the server (20s health check timeout)."
                        : rawMessage};
        case ErrorCode::Replaced:
            return {"Disconnected", "Another connection signed in with your account."};
        case ErrorCode::RoomNotFound:
            return {"Room Not Found",
                    isBlankText(rawMessage) ? "The room no longer exists." : rawMessage};
        case ErrorCode::RoomFull:
            return {"Room Full",
                    isBlankText(rawMessage) ? "This room is full." : rawMessage};
        default: {
            std::string msg = isBlankText(rawMessage)
                                  ? (std::string(errorCodeName(code)) + ".")
                                  : rawMessage;
            return {"Disconnected", std::move(msg)};
        }
    }
}

bool channelIsReliable(xc::protocol::DeliveryChannel ch) noexcept {
    using xc::protocol::DeliveryChannel;
    return ch == DeliveryChannel::ReliableOrdered || ch == DeliveryChannel::ReliableUnordered;
}

}  // namespace

MultiplayerSession::MultiplayerSession(MultiplayerConfig config,
                                       std::shared_ptr<IHttpTransport> httpTransport,
                                       xc::core::RoomContext* roomContext) noexcept
    : config_(std::move(config)),
      restClient_(std::move(httpTransport)),
      roomContext_(roomContext) {
    config_.sanitize();
    publishSnapshot();
}

MultiplayerSession::~MultiplayerSession() noexcept {
    shuttingDown_.store(true, std::memory_order_release);
    connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
    disconnectInternal(false);
    clearRoomContext();

    for (auto& slot : workers_) {
        if (slot.thread.joinable()) {
            try {
                slot.thread.join();
            } catch (...) {
            }
        }
    }
    workers_.clear();
}

void MultiplayerSession::setIdentity(PlayerIdentity identity) noexcept {
    try {
        identity_ = std::move(identity);
        if (identity_.userName.empty()) {
            identity_.userName = "Player";
        }
        if (identity_.modVersion.empty()) {
            identity_.modVersion = kUnknownModVersion;
        }
    } catch (...) {
    }
}

void MultiplayerSession::setConfig(MultiplayerConfig config) noexcept {
    try {
        config_ = std::move(config);
        config_.sanitize();
    } catch (...) {
    }
}

void MultiplayerSession::setCallbacks(SessionCallbacks callbacks) noexcept {
    try {
        callbacks_ = std::move(callbacks);
    } catch (...) {
    }
}

void MultiplayerSession::setRoomContext(xc::core::RoomContext* roomContext) noexcept {
    roomContext_ = roomContext;
    if (state_.inRoom) {
        syncRoomContext();
    }
}

RoomSnapshot MultiplayerSession::snapshot() const noexcept {
    try {
        std::lock_guard<std::mutex> lock(snapshotMutex_);
        return publishedSnapshot_;
    } catch (...) {
        return {};
    }
}

int64_t MultiplayerSession::nowMonoMs() noexcept {
    auto now = std::chrono::steady_clock::now().time_since_epoch();
    return std::chrono::duration_cast<std::chrono::milliseconds>(now).count();
}

int64_t MultiplayerSession::serverTimeMs() const noexcept {
    const int64_t localMs = nowMonoMs();
    if (clockSync_.SampleCount() > 0) {
        return clockSync_.ToServerTimeMs(localMs);
    }
    if (hasFallbackClockOffset_) {
        return localMs + fallbackClockOffsetMs_;
    }
    return localMs;
}

int64_t MultiplayerSession::toLocalMonoMs(int64_t serverTimeMsValue) const noexcept {
    if (clockSync_.SampleCount() > 0) {
        return clockSync_.ToLocalTimeMs(serverTimeMsValue);
    }
    if (hasFallbackClockOffset_) {
        return serverTimeMsValue - fallbackClockOffsetMs_;
    }
    return serverTimeMsValue;
}

bool MultiplayerSession::createRoom() noexcept {
    try {
        reapFinishedWorkers();
        const uint64_t attempt = connectAttemptId_.fetch_add(1, std::memory_order_acq_rel) + 1;
        const std::string serverUrl = config_.serverUrl;
        auto transport = restClient_.transport();
        if (!transport) {
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "HTTP transport not configured";
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
            return false;
        }

        disconnectInternal(true);
        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Connecting;
        publishSnapshot();
        clearRoomContext();
        notifyRoomChanged();

        launchRestWork(attempt, [transport, serverUrl, attempt]() -> PendingRestResult {
            PendingRestResult r;
            r.attemptId = attempt;
            r.serverUrl = serverUrl;
            RestClient client(transport);
            auto res = client.createRoom(serverUrl);
            if (!res) {
                r.ok = false;
                r.error = "Could not create room: " + res.error;
                return r;
            }
            r.ok = true;
            r.roomCode = res.value.code;
            r.hostKey = res.value.hostKey;
            r.udpPort = res.value.udpPort;
            return r;
        });
        return true;
    } catch (...) {
        return false;
    }
}

bool MultiplayerSession::joinRoom(const std::string& code) noexcept {
    try {
        reapFinishedWorkers();
        std::string cleanCode = normalizeRoomCode(code);
        if (cleanCode.empty()) {
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "Room code is empty";
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
            return false;
        }

        const uint64_t attempt = connectAttemptId_.fetch_add(1, std::memory_order_acq_rel) + 1;
        const std::string serverUrl = config_.serverUrl;
        auto transport = restClient_.transport();
        if (!transport) {
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "HTTP transport not configured";
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
            return false;
        }

        disconnectInternal(true);
        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Connecting;
        publishSnapshot();
        clearRoomContext();
        notifyRoomChanged();

        launchRestWork(attempt, [transport, serverUrl, cleanCode, attempt]() -> PendingRestResult {
            PendingRestResult r;
            r.attemptId = attempt;
            r.serverUrl = serverUrl;
            RestClient client(transport);
            auto status = client.getStatus(serverUrl);
            if (!status) {
                r.ok = false;
                r.error = "Could not reach server: " + status.error;
                return r;
            }
            if (status.value.protocolVersion != static_cast<int>(xc::protocol::ProtocolInfo::kProtocolVersion)) {
                r.ok = false;
                r.error = "Incompatible protocol version: server=" +
                          std::to_string(status.value.protocolVersion) +
                          ", client=" + std::to_string(xc::protocol::ProtocolInfo::kProtocolVersion);
                return r;
            }
            r.ok = true;
            r.roomCode = cleanCode;
            r.udpPort = status.value.udpPort;
            return r;
        });
        return true;
    } catch (...) {
        return false;
    }
}

bool MultiplayerSession::quickPlay(xc::protocol::DifficultyMask diffMask) noexcept {
    try {
        reapFinishedWorkers();
        const uint64_t attempt = connectAttemptId_.fetch_add(1, std::memory_order_acq_rel) + 1;
        const std::string serverUrl = config_.serverUrl;
        auto transport = restClient_.transport();
        if (!transport) {
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "HTTP transport not configured";
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
            return false;
        }

        disconnectInternal(true);
        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Connecting;
        publishSnapshot();
        clearRoomContext();
        notifyRoomChanged();

        launchRestWork(attempt, [transport, serverUrl, diffMask, attempt]() -> PendingRestResult {
            PendingRestResult r;
            r.attemptId = attempt;
            r.serverUrl = serverUrl;
            RestClient client(transport);
            auto qp = client.quickPlay(serverUrl, diffMask);
            if (!qp) {
                r.ok = false;
                r.error = "Could not start Quick Play: " + qp.error;
                return r;
            }
            r.ok = true;
            r.roomCode = qp.value.code;
            r.udpPort = qp.value.udpPort;
            return r;
        });
        return true;
    } catch (...) {
        return false;
    }
}

void MultiplayerSession::leaveRoom() noexcept {
    try {
        connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
        disconnectInternal(true);
        state_ = RoomSnapshot{};
        localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
        lastMapProgressSent_ = -1;
        lastMapProgressMonoMs_ = 0;
        resultSentForCurrentRound_ = false;
        publishSnapshot();
        clearRoomContext();
        notifyRoomChanged();
    } catch (...) {
    }
}

void MultiplayerSession::tick() noexcept {
    try {
        reapFinishedWorkers();

        // 1. Drain completed async REST calls.
        std::deque<PendingRestResult> restBatch;
        {
            std::lock_guard<std::mutex> lock(restMutex_);
            restBatch.swap(pendingRestResults_);
        }
        for (const auto& res : restBatch) {
            handleRestCompletion(res);
        }

        // 2. Drain ENet events from background worker.
        std::vector<xc::core::EnetEvent> events;
        enetClient_.drainEvents(events);
        for (const auto& ev : events) {
            handleEnetEvent(ev);
            if (state_.connectionState == ConnectionState::Disconnected) {
                break;
            }
        }

        // 3. Periodic clock-sync Ping burst + steady 2s pings + 20s server health check timeout.
        const int64_t nowMs = nowMonoMs();
        if (state_.connectionState == ConnectionState::Handshaking ||
            state_.connectionState == ConnectionState::Connected ||
            state_.connectionState == ConnectionState::InRoom) {
            if (lastServerPacketMonoMs_ > 0 && (nowMs - lastServerPacketMonoMs_) >= kHealthCheckTimeoutMs) {
                const std::string title = "Connection Timed Out";
                const std::string reason = "Lost connection to the server (20s health check timeout).";
                connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
                disconnectInternal(false);
                state_ = RoomSnapshot{};
                state_.connectionState = ConnectionState::Disconnected;
                state_.lastDisconnectTitle = title;
                state_.lastError = reason;
                localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
                resultSentForCurrentRound_ = false;
                publishSnapshot();
                clearRoomContext();
                notifyError(reason);
                notifyRoomChanged();
                return;
            }
            if (state_.connectionState == ConnectionState::Connected ||
                state_.connectionState == ConnectionState::InRoom) {
                sendPingIfDue(nowMs);
            }
        }
    } catch (...) {
    }
}

// --- Lobby & Room Actions ---

bool MultiplayerSession::setReady(bool ready) noexcept {
    xc::protocol::MapAvailability avail = localMapAvailability_;
    if (const auto* lp = state_.localPlayer()) {
        if (lp->mapAvailability != xc::protocol::MapAvailability::Unknown) {
            avail = lp->mapAvailability;
        }
    }
    xc::protocol::SetPlayerStatePacket pkt;
    pkt.isReady = ready;
    pkt.mapAvailability = avail;
    return sendPacket(pkt);
}

bool MultiplayerSession::setMapAvailability(xc::protocol::MapAvailability availability) noexcept {
    bool localReady = false;
    xc::protocol::MapAvailability serverAvail = xc::protocol::MapAvailability::Unknown;
    if (const auto* lp = state_.localPlayer()) {
        localReady = lp->isReady;
        serverAvail = lp->mapAvailability;
    }
    bool keepReady = localReady &&
        (availability == xc::protocol::MapAvailability::Ready ||
         (state_.kind == xc::protocol::RoomKind::QuickPlay &&
          availability != xc::protocol::MapAvailability::Unavailable &&
          availability != xc::protocol::MapAvailability::MissingMods));

    if (localMapAvailability_ == availability &&
        (serverAvail == availability || serverAvail == xc::protocol::MapAvailability::Unknown) &&
        localReady == keepReady) {
        return true;
    }

    localMapAvailability_ = availability;
    xc::protocol::SetPlayerStatePacket pkt;
    pkt.isReady = keepReady;
    pkt.mapAvailability = availability;
    return sendPacket(pkt);
}

bool MultiplayerSession::selectLevel(const xc::protocol::LevelSelection& selection) noexcept {
    xc::protocol::SelectLevelPacket pkt;
    pkt.selection = selection;
    return sendPacket(pkt);
}

bool MultiplayerSession::sendRoomSettingsPacket(const xc::protocol::RoomSettings& settings) noexcept {
    xc::protocol::RoomSettingsPacket pkt;
    pkt.settings = settings;
    return sendPacket(pkt);
}

bool MultiplayerSession::sendRoomRulesPacket(const std::vector<std::string>& normalizedMods) noexcept {
    xc::protocol::RoomRulesPacket pkt;
    pkt.forbiddenModIds = normalizedMods;
    return sendPacket(pkt);
}

bool MultiplayerSession::updateSettings(const xc::protocol::RoomSettings& settings) noexcept {
    if (!state_.inRoom || !state_.isHost()) {
        return false;
    }
    const bool rememberedChanged = hasRememberedRoomSettingsChanged(state_.settings, settings);
    bool sent = sendRoomSettingsPacket(settings);
    if (rememberedChanged && state_.kind != xc::protocol::RoomKind::QuickPlay) {
        config_.roomDefaults = sanitizeRoomDefaultsForStorage(settings);
        notifyConfigChanged();
    }
    return sent;
}

bool MultiplayerSession::updateRules(const std::vector<std::string>& forbiddenMods) noexcept {
    if (!state_.inRoom || !state_.isHost()) {
        return false;
    }
    std::vector<std::string> normalized = normalizeForbiddenModIds(forbiddenMods);
    bool sent = sendRoomRulesPacket(normalized);
    if (state_.kind != xc::protocol::RoomKind::QuickPlay) {
        config_.roomForbiddenMods = std::move(normalized);
        notifyConfigChanged();
    }
    return sent;
}

void MultiplayerSession::tryApplyPendingHostDefaults() noexcept {
    if (!pendingHostDefaultsApply_ || !state_.inRoom || !state_.isHost() ||
        state_.kind == xc::protocol::RoomKind::QuickPlay) {
        pendingHostDefaultsApply_ = false;
        return;
    }
    // The server rejects RoomSettings/RoomRules outside RoomPhase::Lobby; wait for ResultsPacket.
    if (state_.phase != xc::protocol::RoomPhase::Lobby) {
        return;
    }
    pendingHostDefaultsApply_ = false;

    if (auto merged = mergeRoomDefaultsForRoom(state_.settings, config_.roomDefaults)) {
        (void)sendRoomSettingsPacket(*merged);
    }
    if (auto rules = buildRulesToApplyForRoom(state_.forbiddenModIds, config_.roomForbiddenMods)) {
        (void)sendRoomRulesPacket(*rules);
    }
}

bool MultiplayerSession::suggest(const xc::protocol::Suggestion& suggestion) noexcept {
    xc::protocol::SuggestPacket pkt;
    pkt.suggestion = suggestion;
    return sendPacket(pkt);
}

bool MultiplayerSession::setPlayerOptions(const xc::protocol::PlayerOptions& options) noexcept {
    xc::protocol::SetPlayerOptionsPacket pkt;
    pkt.options = options;
    return sendPacket(pkt);
}

bool MultiplayerSession::setAvatarLook(const xc::protocol::AvatarLook& look) noexcept {
    try {
        localAvatarLook_ = look;
        if (state_.connectionState == ConnectionState::Connected ||
            state_.connectionState == ConnectionState::InRoom) {
            xc::protocol::SetAvatarLookPacket pkt;
            pkt.look = look;
            return sendPacket(pkt);
        }
        return true;
    } catch (...) {
        return false;
    }
}

bool MultiplayerSession::startRound(bool force) noexcept {
    xc::protocol::StartRequestPacket pkt;
    pkt.force = force;
    return sendPacket(pkt);
}

bool MultiplayerSession::cancelStart() noexcept {
    return sendPacket(xc::protocol::CancelStartPacket{});
}

bool MultiplayerSession::stopRound() noexcept {
    return sendPacket(xc::protocol::StopRoundPacket{});
}

bool MultiplayerSession::kickPlayer(int32_t playerId) noexcept {
    xc::protocol::KickPlayerPacket pkt;
    pkt.playerId = playerId;
    return sendPacket(pkt);
}

bool MultiplayerSession::banPlayer(int32_t playerId) noexcept {
    xc::protocol::BanPlayerPacket pkt;
    pkt.playerId = playerId;
    return sendPacket(pkt);
}

bool MultiplayerSession::transferHost(int32_t playerId) noexcept {
    xc::protocol::TransferHostPacket pkt;
    pkt.playerId = playerId;
    return sendPacket(pkt);
}

bool MultiplayerSession::rerollCode() noexcept {
    return sendPacket(xc::protocol::RerollCodePacket{});
}

// --- Gameplay & MapShare Actions ---

bool MultiplayerSession::sendLevelLoaded(bool ok) noexcept {
    xc::protocol::LevelLoadedPacket pkt;
    pkt.success = ok;
    return sendPacket(pkt);
}

bool MultiplayerSession::sendScore(const xc::protocol::ScoreSnapshot& score) noexcept {
    xc::protocol::ScoreUpdatePacket pkt;
    pkt.score = score;
    return sendPacket(pkt);
}

bool MultiplayerSession::sendPose(const xc::protocol::PlayerPose& pose) noexcept {
    if (!pose.IsValid()) {
        return false;
    }
    xc::protocol::PoseUpdatePacket pkt;
    pkt.pose = pose;
    return sendPacket(pkt);
}

bool MultiplayerSession::sendNoteEvents(const std::vector<xc::protocol::NoteEvent>& events) noexcept {
    if (events.empty()) {
        return true;
    }
    try {
        bool allSent = true;
        size_t offset = 0;
        while (offset < events.size()) {
            size_t count = std::min(xc::protocol::NoteEventsPacket::kMaxEvents, events.size() - offset);
            xc::protocol::NoteEventsPacket pkt;
            pkt.events.assign(events.begin() + static_cast<std::ptrdiff_t>(offset),
                              events.begin() + static_cast<std::ptrdiff_t>(offset + count));
            if (!sendPacket(pkt)) {
                allSent = false;
            }
            offset += count;
        }
        return allSent;
    } catch (...) {
        return false;
    }
}

bool MultiplayerSession::sendLevelFinished(const xc::protocol::PlayerResult& result) noexcept {
    if (resultSentForCurrentRound_ || !state_.inRoom ||
        (state_.phase != xc::protocol::RoomPhase::Playing &&
         state_.phase != xc::protocol::RoomPhase::Loading)) {
        return false;
    }
    xc::protocol::LevelFinishedPacket pkt;
    pkt.result = result;
    if (sendPacket(pkt)) {
        resultSentForCurrentRound_ = true;
        return true;
    }
    return false;
}

bool MultiplayerSession::sendMapProgress(uint8_t percent) noexcept {
    const uint8_t clamped = std::min<uint8_t>(percent, 100);
    const int64_t nowMs = nowMonoMs();
    if (static_cast<int>(clamped) == lastMapProgressSent_) {
        return true;
    }
    if (clamped > 0 && clamped < 100 && lastMapProgressSent_ >= 0) {
        const int delta = std::abs(static_cast<int>(clamped) - lastMapProgressSent_);
        if (delta < 5 || (nowMs - lastMapProgressMonoMs_) < 200) {
            return true;
        }
    }
    lastMapProgressSent_ = static_cast<int>(clamped);
    lastMapProgressMonoMs_ = nowMs;
    if (state_.inRoom && state_.localPlayerId != 0) {
        state_.downloadPercent[state_.localPlayerId] = clamped;
        publishSnapshot();
    }
    xc::protocol::MapProgressPacket pkt;
    pkt.percent = clamped;
    return sendPacket(pkt);
}

bool MultiplayerSession::requestMapShare(const std::string& hash) noexcept {
    xc::protocol::RequestMapSharePacket pkt;
    pkt.hash = hash;
    return sendPacket(pkt);
}

bool MultiplayerSession::joinRunningRound() noexcept {
    return sendPacket(xc::protocol::JoinRoundPacket{});
}

// --- Internal Helpers ---

void MultiplayerSession::launchRestWork(uint64_t attemptId, std::function<PendingRestResult()> work) noexcept {
    try {
        auto finished = std::make_shared<std::atomic<bool>>(false);
        std::thread t([this, attemptId, work = std::move(work), finished]() {
            PendingRestResult res;
            res.attemptId = attemptId;
            try {
                res = work();
            } catch (const std::exception& ex) {
                res.ok = false;
                res.error = ex.what();
            } catch (...) {
                res.ok = false;
                res.error = "REST worker exception";
            }
            if (!shuttingDown_.load(std::memory_order_acquire)) {
                try {
                    std::lock_guard<std::mutex> lock(restMutex_);
                    pendingRestResults_.push_back(std::move(res));
                } catch (...) {
                }
            }
            finished->store(true, std::memory_order_release);
        });
        workers_.push_back(WorkerSlot{std::move(t), std::move(finished)});
    } catch (...) {
    }
}

void MultiplayerSession::reapFinishedWorkers() noexcept {
    try {
        for (auto it = workers_.begin(); it != workers_.end();) {
            if (it->finished && it->finished->load(std::memory_order_acquire)) {
                if (it->thread.joinable()) {
                    it->thread.join();
                }
                it = workers_.erase(it);
            } else {
                ++it;
            }
        }
    } catch (...) {
    }
}

void MultiplayerSession::handleRestCompletion(const PendingRestResult& res) noexcept {
    if (res.attemptId != connectAttemptId_.load(std::memory_order_acquire)) {
        return;  // Superseded by a newer attempt or leaveRoom().
    }
    if (!res.ok) {
        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Disconnected;
        state_.lastDisconnectTitle = "Connection Failed";
        state_.lastError = res.error;
        publishSnapshot();
        clearRoomContext();
        notifyError(state_.lastError);
        notifyRoomChanged();
        return;
    }

    connectAndJoin(res.serverUrl, res.udpPort, res.roomCode, res.hostKey);
}

void MultiplayerSession::connectAndJoin(const std::string& serverUrl,
                                        uint16_t udpPort,
                                        const std::string& roomCode,
                                        const std::string& hostKey) noexcept {
    try {
        xc::core::ParsedServerUrl parsed;
        if (!xc::core::parseServerUrl(serverUrl, parsed) || parsed.host.empty()) {
            state_ = RoomSnapshot{};
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "Invalid server URL: " + serverUrl;
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
            return;
        }

        disconnectInternal(false);

        activeServerUrl_ = serverUrl;
        pendingJoinCode_ = roomCode;
        pendingJoinHostKey_ = hostKey;
        pendingFatalError_.reset();
        clockSync_.Reset();
        pingsSent_ = 0;
        nextPingMonoMs_ = 0;
        lastServerPacketMonoMs_ = 0;
        fallbackClockOffsetMs_ = 0;
        hasFallbackClockOffset_ = false;
        localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
        resultSentForCurrentRound_ = false;

        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Connecting;
        state_.hostKey = hostKey;
        publishSnapshot();
        notifyRoomChanged();

        if (!enetClient_.connect(parsed.host, udpPort, xc::protocol::ProtocolInfo::kEnetConnectionMagic)) {
            pendingJoinCode_.clear();
            pendingJoinHostKey_.clear();
            state_.connectionState = ConnectionState::Disconnected;
            state_.lastDisconnectTitle = "Connection Failed";
            state_.lastError = "Could not start ENet connection to " + parsed.host + ":" + std::to_string(udpPort);
            publishSnapshot();
            notifyError(state_.lastError);
            notifyRoomChanged();
        }
    } catch (...) {
    }
}

void MultiplayerSession::disconnectInternal(bool sendLeave) noexcept {
    pendingHostDefaultsApply_ = false;
    if (sendLeave && enetClient_.isConnected()) {
        (void)sendPacket(xc::protocol::LeaveRoomPacket{});
        // Give the ENet background loop one brief tick to flush LeaveRoom before disconnect_now.
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    enetClient_.disconnect();
    // Discard any stale queued events from the previous connection.
    std::vector<xc::core::EnetEvent> discard;
    enetClient_.drainEvents(discard);
    pendingJoinCode_.clear();
    pendingJoinHostKey_.clear();
    pendingFatalError_.reset();
    clockSync_.Reset();
    pingsSent_ = 0;
    nextPingMonoMs_ = 0;
    lastServerPacketMonoMs_ = 0;
    fallbackClockOffsetMs_ = 0;
    hasFallbackClockOffset_ = false;
}

void MultiplayerSession::handleEnetEvent(const xc::core::EnetEvent& ev) noexcept {
    using xc::core::EnetEventType;
    switch (ev.type) {
        case EnetEventType::Connected:
            if (state_.connectionState == ConnectionState::Connecting) {
                lastServerPacketMonoMs_ = nowMonoMs();
                state_.connectionState = ConnectionState::Handshaking;
                publishSnapshot();
                notifyRoomChanged();
                sendHello();
            }
            break;

        case EnetEventType::PacketReceived: {
            lastServerPacketMonoMs_ = nowMonoMs();
            auto decoded = serializer_.Decode(std::span<const uint8_t>(ev.payload.data(), ev.payload.size()));
            if (decoded) {
                handleDecodedPacket(decoded.value);
            }
            break;
        }

        case EnetEventType::Disconnected: {
            if (state_.connectionState == ConnectionState::Disconnected) {
                break;
            }
            const bool wasInRoomOrConnected =
                state_.inRoom ||
                state_.connectionState == ConnectionState::Connected ||
                state_.connectionState == ConnectionState::Handshaking;
            std::string title;
            std::string reason;
            if (pendingFatalError_.has_value()) {
                auto [t, msg] = formatDisconnectNotice(pendingFatalError_->code, pendingFatalError_->message);
                title = std::move(t);
                reason = std::move(msg);
            } else if (ev.data != 0) {
                auto code = static_cast<xc::protocol::ErrorCode>(ev.data);
                auto [t, msg] = formatDisconnectNotice(code, {});
                title = std::move(t);
                reason = std::move(msg);
            } else if (ev.message == "Connection timed out") {
                title = "Connection Timed Out";
                reason = "Lost connection to the server (20s health check timeout).";
            } else {
                title = wasInRoomOrConnected ? "Disconnected" : "Connection Failed";
                reason = wasInRoomOrConnected ? "Disconnected from the server."
                                              : "Could not connect to the game server.";
            }

            connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
            disconnectInternal(false);
            state_ = RoomSnapshot{};
            state_.connectionState = ConnectionState::Disconnected;
            state_.lastDisconnectTitle = title;
            state_.lastError = reason;
            localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
            resultSentForCurrentRound_ = false;
            publishSnapshot();
            clearRoomContext();
            notifyError(reason);
            notifyRoomChanged();
            break;
        }

        case EnetEventType::Error: {
            const bool wasInRoomOrConnected =
                state_.inRoom || state_.connectionState == ConnectionState::Connected;
            std::string err = ev.message.empty() ? "ENet transport error" : ev.message;
            connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
            disconnectInternal(false);
            state_ = RoomSnapshot{};
            state_.connectionState = ConnectionState::Disconnected;
            state_.lastDisconnectTitle = wasInRoomOrConnected ? "Disconnected" : "Connection Failed";
            state_.lastError = err;
            localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
            resultSentForCurrentRound_ = false;
            publishSnapshot();
            clearRoomContext();
            notifyError(err);
            notifyRoomChanged();
            break;
        }
    }
}

void MultiplayerSession::handleDecodedPacket(const xc::protocol::Packet& packet) noexcept {
    using namespace xc::protocol;

    if (const auto* err = std::get_if<ErrorPacket>(&packet)) {
        handleErrorPacket(*err);
        return;
    }

    if (const auto* welcome = std::get_if<WelcomePacket>(&packet)) {
        if (state_.connectionState == ConnectionState::Handshaking) {
            handleWelcome(*welcome);
        }
        return;
    }

    // Ignore other packets until handshake finishes.
    if (state_.connectionState != ConnectionState::Connected &&
        state_.connectionState != ConnectionState::InRoom) {
        return;
    }

    if (const auto* pong = std::get_if<PongPacket>(&packet)) {
        handlePong(*pong);
        return;
    }
    if (const auto* roomState = std::get_if<RoomStatePacket>(&packet)) {
        handleRoomState(*roomState);
        return;
    }
    if (const auto* load = std::get_if<LoadLevelPacket>(&packet)) {
        handleLoadLevel(*load);
        return;
    }
    if (const auto* start = std::get_if<LevelStartPacket>(&packet)) {
        handleLevelStart(*start);
        return;
    }
    if (const auto* results = std::get_if<ResultsPacket>(&packet)) {
        handleResults(*results);
        return;
    }
    if (const auto* notes = std::get_if<PlayerNoteEventsPacket>(&packet)) {
        auto cb = callbacks_.onPlayerNoteEvents;
        if (cb) {
            try { cb(*notes); } catch (...) {}
        }
        return;
    }
    if (const auto* shareStatus = std::get_if<MapShareStatusPacket>(&packet)) {
        auto cb = callbacks_.onMapShareStatus;
        if (cb) {
            try { cb(*shareStatus); } catch (...) {}
        }
        return;
    }
    if (const auto* upload = std::get_if<UploadMapSharePacket>(&packet)) {
        auto cb = callbacks_.onUploadMapShare;
        if (cb) {
            try { cb(*upload); } catch (...) {}
        }
        return;
    }
    if (const auto* pose = std::get_if<PlayerPosePacket>(&packet)) {
        // 30 Hz per player: fire pose callback directly without triggering UI RoomStateChanged rebuilds.
        auto cb = callbacks_.onPlayerPose;
        if (cb) {
            try { cb(*pose); } catch (...) {}
        }
        return;
    }

    if (!state_.inRoom) {
        return;
    }

    if (const auto* codeChanged = std::get_if<RoomCodeChangedPacket>(&packet)) {
        state_.roomCode = codeChanged->roomCode;
        publishSnapshot();
        syncRoomContext();
        notifyRoomChanged();
        return;
    }
    if (const auto* score = std::get_if<PlayerScorePacket>(&packet)) {
        state_.receiveScore(*score);
        publishSnapshot();
        auto cb = callbacks_.onPlayerScore;
        if (cb) {
            try { cb(*score); } catch (...) {}
        }
        notifyRoomChanged();
        return;
    }
    if (const auto* joined = std::get_if<PlayerJoinedPacket>(&packet)) {
        bool updated = false;
        for (auto& p : state_.players) {
            if (p.info.playerId == joined->player.info.playerId) {
                p = joined->player;
                updated = true;
                break;
            }
        }
        if (!updated) {
            state_.players.push_back(joined->player);
            sortPlayersLocked();
        }
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* left = std::get_if<PlayerLeftPacket>(&packet)) {
        const int32_t pid = left->playerId;
        state_.players.erase(
            std::remove_if(state_.players.begin(), state_.players.end(),
                           [pid](const RoomPlayer& p) { return p.info.playerId == pid; }),
            state_.players.end());
        state_.ruleViolatorIds.erase(
            std::remove(state_.ruleViolatorIds.begin(), state_.ruleViolatorIds.end(), pid),
            state_.ruleViolatorIds.end());
        state_.currentParticipants.erase(
            std::remove(state_.currentParticipants.begin(), state_.currentParticipants.end(), pid),
            state_.currentParticipants.end());
        state_.liveScores.erase(pid);
        state_.playerPingsMs.erase(pid);
        state_.downloadPercent.erase(pid);
        state_.suggestions.erase(pid);
        state_.playerOptions.erase(pid);
        state_.avatarLooks.erase(pid);
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* changed = std::get_if<PlayerStateChangedPacket>(&packet)) {
        for (auto& p : state_.players) {
            if (p.info.playerId == changed->playerId) {
                p.isReady = changed->isReady;
                p.mapAvailability = changed->mapAvailability;
                break;
            }
        }
        if (changed->playerId == state_.localPlayerId) {
            localMapAvailability_ = changed->mapAvailability;
        }
        if (changed->mapAvailability != MapAvailability::Downloading) {
            state_.downloadPercent.erase(changed->playerId);
        }
        auto it = std::find(state_.ruleViolatorIds.begin(), state_.ruleViolatorIds.end(), changed->playerId);
        if (changed->violatesRules) {
            if (it == state_.ruleViolatorIds.end()) {
                state_.ruleViolatorIds.push_back(changed->playerId);
            }
        } else if (it != state_.ruleViolatorIds.end()) {
            state_.ruleViolatorIds.erase(it);
        }
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* host = std::get_if<HostChangedPacket>(&packet)) {
        const bool wasHost = state_.isHost();
        state_.hostPlayerId = host->hostPlayerId;
        if (!state_.isHost()) {
            pendingHostDefaultsApply_ = false;
        } else if (!wasHost && state_.kind != xc::protocol::RoomKind::QuickPlay) {
            pendingHostDefaultsApply_ = true;
            tryApplyPendingHostDefaults();
        }
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* picker = std::get_if<PickerChangedPacket>(&packet)) {
        state_.pickerPlayerId = picker->playerId;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* selected = std::get_if<SelectLevelPacket>(&packet)) {
        state_.selectMap(selected->selection);
        localMapAvailability_ = MapAvailability::Unknown;
        lastMapProgressSent_ = -1;
        lastMapProgressMonoMs_ = 0;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* settings = std::get_if<RoomSettingsPacket>(&packet)) {
        state_.settings = settings->settings;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* rules = std::get_if<RoomRulesPacket>(&packet)) {
        state_.forbiddenModIds = rules->forbiddenModIds;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* countdown = std::get_if<RoomCountdownPacket>(&packet)) {
        state_.startStage = countdown->stage;
        state_.countdownEndServerMs = countdown->endServerMs;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* pings = std::get_if<PlayerPingsPacket>(&packet)) {
        for (const auto& entry : pings->pings) {
            state_.playerPingsMs[entry.playerId] = entry.roundTripMs;
        }
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* prog = std::get_if<PlayerMapProgressPacket>(&packet)) {
        state_.downloadPercent[prog->playerId] = prog->percent;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* sug = std::get_if<PlayerSuggestionPacket>(&packet)) {
        if (sug->suggestion.IsEmpty()) {
            state_.suggestions.erase(sug->playerId);
        } else {
            state_.suggestions[sug->playerId] = sug->suggestion;
        }
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* opts = std::get_if<PlayerOptionsPacket>(&packet)) {
        state_.playerOptions[opts->playerId] = opts->options;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
    if (const auto* look = std::get_if<PlayerAvatarLookPacket>(&packet)) {
        state_.avatarLooks[look->playerId] = look->look;
        publishSnapshot();
        notifyRoomChanged();
        return;
    }
}

void MultiplayerSession::handleWelcome(const xc::protocol::WelcomePacket& pkt) noexcept {
    state_.localPlayerId = pkt.playerId;
    state_.serverVersion = pkt.serverVersion;
    state_.connectionState = ConnectionState::Connected;

    const int64_t nowMs = nowMonoMs();
    fallbackClockOffsetMs_ = pkt.serverTimeMs - nowMs;
    hasFallbackClockOffset_ = true;
    state_.clockOffsetMs = fallbackClockOffsetMs_;
    state_.clockSynced = false;
    pingsSent_ = 0;
    nextPingMonoMs_ = nowMs;

    publishSnapshot();
    notifyRoomChanged();

    sendClientMods();
    if (localAvatarLook_.has_value() && !localAvatarLook_->entries.empty()) {
        xc::protocol::SetAvatarLookPacket lookPkt;
        lookPkt.look = *localAvatarLook_;
        (void)sendPacket(lookPkt);
    }

    if (!pendingJoinCode_.empty()) {
        xc::protocol::JoinRoomPacket joinPkt;
        joinPkt.roomCode = pendingJoinCode_;
        joinPkt.hostKey = pendingJoinHostKey_;
        (void)sendPacket(joinPkt);
    }

    sendPingIfDue(nowMs);
}

void MultiplayerSession::handleErrorPacket(const xc::protocol::ErrorPacket& pkt) noexcept {
    if (pkt.isFatal || isTerminalErrorCode(pkt.code)) {
        pendingFatalError_ = pkt;
    }

    if (isTerminalErrorCode(pkt.code)) {
        auto [title, msg] = formatDisconnectNotice(pkt.code, pkt.message);

        connectAttemptId_.fetch_add(1, std::memory_order_acq_rel);
        disconnectInternal(false);
        state_ = RoomSnapshot{};
        state_.connectionState = ConnectionState::Disconnected;
        state_.lastDisconnectTitle = title;
        state_.lastError = msg;
        localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
        resultSentForCurrentRound_ = false;
        publishSnapshot();
        clearRoomContext();
        notifyError(msg);
        notifyRoomChanged();
        return;
    }

    if (pkt.code == xc::protocol::ErrorCode::RoundCancelled && callbacks_.onLoadRejected) {
        try { callbacks_.onLoadRejected(); } catch (...) {}
    }
    const std::string formatted = std::string(errorCodeName(pkt.code)) + ": " + pkt.message;
    state_.lastError = formatted;
    publishSnapshot();
    notifyError(formatted);
    notifyRoomChanged();
}

void MultiplayerSession::handlePong(const xc::protocol::PongPacket& pkt) noexcept {
    const int64_t nowMs = nowMonoMs();
    lastServerPacketMonoMs_ = nowMs;
    clockSync_.AddSample(pkt.clientTimeMs, pkt.serverTimeMs, nowMs);

    state_.clockOffsetMs = clockSync_.SampleCount() > 0 ? clockSync_.OffsetMs() : fallbackClockOffsetMs_;
    state_.clockSynced = clockSync_.IsSynchronized();
    state_.rttMs = clockSync_.RoundTripMs() > 0 ? clockSync_.RoundTripMs() : static_cast<int64_t>(enetClient_.roundTripTimeMs());
    publishSnapshot();
}

void MultiplayerSession::handleRoomState(const xc::protocol::RoomStatePacket& pkt) noexcept {
    pendingJoinCode_.clear();
    pendingJoinHostKey_.clear();

    state_.connectionState = ConnectionState::InRoom;
    state_.inRoom = true;
    state_.roomCode = pkt.roomCode;
    state_.phase = pkt.phase;
    state_.currentParticipants.clear();
    state_.awaitingRoster = pkt.phase == xc::protocol::RoomPhase::Playing;
    state_.hostPlayerId = pkt.hostPlayerId;
    state_.pickerPlayerId = pkt.pickerPlayerId;
    state_.settings = pkt.settings;
    ++state_.selectionRevision;
    state_.selection = pkt.selection;
    state_.players = pkt.players;
    sortPlayersLocked();
    state_.roundStartTimeServerMs = pkt.roundStartTimeServerMs;
    state_.forbiddenModIds = pkt.forbiddenModIds;
    state_.ruleViolatorIds = pkt.ruleViolatorIds;
    state_.kind = pkt.kind;
    state_.difficulties = pkt.difficulties;
    state_.startStage = pkt.startStage;
    state_.countdownEndServerMs = pkt.countdownEndServerMs;
    state_.voiceToken = pkt.voiceToken;
    state_.lastDisconnectTitle.clear();
    state_.lastError.clear();

    if (const auto* lp = state_.localPlayer()) {
        localMapAvailability_ = lp->mapAvailability;
    } else {
        localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
    }
    lastMapProgressSent_ = -1;
    lastMapProgressMonoMs_ = 0;

    pendingHostDefaultsApply_ = false;
    if (state_.isHost() && state_.kind != xc::protocol::RoomKind::QuickPlay) {
        pendingHostDefaultsApply_ = true;
        tryApplyPendingHostDefaults();
    }

    publishSnapshot();
    syncRoomContext();
    notifyRoomChanged();
}

void MultiplayerSession::handleLoadLevel(const xc::protocol::LoadLevelPacket& pkt) noexcept {
    if (!state_.inRoom) {
        return;
    }

    const bool joiningRunningRound = (state_.phase == xc::protocol::RoomPhase::Playing &&
                                      state_.roundStartTimeServerMs > 0);
    state_.currentParticipants = pkt.participantIds;
    resultSentForCurrentRound_ = false;

    if (!joiningRunningRound) {
        state_.phase = xc::protocol::RoomPhase::Loading;
        state_.startStage = xc::protocol::StartStage::None;
        state_.countdownEndServerMs = 0;
        state_.lastResults.reset();
        state_.liveScores.clear();
    }

    publishSnapshot();
    notifyRoomChanged();

    auto cb = callbacks_.onLoadLevel;
    if (cb) {
        try {
            cb(pkt);
        } catch (...) {
        }
    }
}

void MultiplayerSession::handleLevelStart(const xc::protocol::LevelStartPacket& pkt) noexcept {
    if (state_.inRoom) {
        state_.phase = xc::protocol::RoomPhase::Playing;
        state_.awaitingRoster = false;
        state_.roundStartTimeServerMs = pkt.startTimeServerMs;
        state_.currentParticipants = pkt.participantIds;
    }
    publishSnapshot();
    notifyRoomChanged();

    const int64_t localStartMonoMs = toLocalMonoMs(pkt.startTimeServerMs);
    auto cb = callbacks_.onLevelStart;
    if (cb) {
        try {
            cb(pkt, localStartMonoMs);
        } catch (...) {
        }
    }
}

void MultiplayerSession::handleResults(const xc::protocol::ResultsPacket& pkt) noexcept {
    if (state_.inRoom) {
        state_.phase = xc::protocol::RoomPhase::Lobby;
        state_.startStage = xc::protocol::StartStage::None;
        state_.countdownEndServerMs = 0;
        state_.roundStartTimeServerMs = 0;
        state_.awaitingRoster = false;
        state_.currentParticipants.clear();
        state_.lastResults = pkt;
        if (state_.kind == xc::protocol::RoomKind::QuickPlay) {
            state_.selection.reset();
            localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
        }
    }
    resultSentForCurrentRound_ = false;
    tryApplyPendingHostDefaults();
    publishSnapshot();
    notifyRoomChanged();

    auto cb = callbacks_.onResults;
    if (cb) {
        try {
            cb(pkt);
        } catch (...) {
        }
    }
}

void MultiplayerSession::sendPingIfDue(int64_t nowMs) noexcept {
    if (nowMs < nextPingMonoMs_) {
        return;
    }
    xc::protocol::PingPacket ping;
    ping.clientTimeMs = nowMs;
    if (sendPacket(ping)) {
        ++pingsSent_;
        const int64_t interval = (pingsSent_ < kInitialPingCount)
            ? kInitialPingIntervalMs
            : kSteadyPingIntervalMs;
        nextPingMonoMs_ = nowMs + interval;
    }
}

void MultiplayerSession::sendHello() noexcept {
    xc::protocol::HelloPacket hello;
    hello.protocolVersion = xc::protocol::ProtocolInfo::kProtocolVersion;
    hello.modVersion = truncateString(identity_.modVersion, xc::protocol::HelloPacket::kMaxModVersionLength);
    hello.userId = truncateString(identity_.userId, xc::protocol::ProtocolInfo::kMaxUserIdLength);
    hello.userName = truncateString(
        identity_.userName.empty() ? std::string("Player") : identity_.userName,
        xc::protocol::ProtocolInfo::kMaxPlayerNameLength);
    hello.platform = identity_.platform;
    hello.capabilities.push_back("XC.Multiplayer");
    (void)sendPacket(hello);
}

void MultiplayerSession::sendClientMods() noexcept {
    xc::protocol::ClientModsPacket mods;
    const size_t cap = std::min(identity_.installedModIds.size(), xc::protocol::ClientModsPacket::kMaxMods);
    mods.modIds.reserve(cap);
    for (size_t i = 0; i < cap; ++i) {
        if (!identity_.installedModIds[i].empty() &&
            identity_.installedModIds[i].size() <= xc::protocol::ProtocolInfo::kMaxModIdLength) {
            mods.modIds.push_back(identity_.installedModIds[i]);
        }
    }
    (void)sendPacket(mods);
}

template <typename TPacket>
bool MultiplayerSession::sendPacket(const TPacket& packet) noexcept {
    try {
        if (!enetClient_.isConnected()) {
            return false;
        }
        auto encoded = serializer_.Encode(packet);
        if (!encoded) {
            return false;
        }
        const auto ch = TPacket::kChannel;
        return enetClient_.send(
            static_cast<uint8_t>(ch),
            std::move(encoded.value),
            channelIsReliable(ch),
            false);
    } catch (...) {
        return false;
    }
}

void MultiplayerSession::publishSnapshot() noexcept {
    try {
        std::lock_guard<std::mutex> lock(snapshotMutex_);
        publishedSnapshot_ = state_;
    } catch (...) {
    }
}

void MultiplayerSession::notifyRoomChanged() noexcept {
    auto cb = callbacks_.onRoomStateChanged;
    if (!cb) return;
    try {
        RoomSnapshot snap = snapshot();
        cb(snap);
    } catch (...) {
    }
}

void MultiplayerSession::notifyConfigChanged() noexcept {
    auto cb = callbacks_.onConfigChanged;
    if (!cb) return;
    try {
        MultiplayerConfig cfg = config_;
        cb(cfg);
    } catch (...) {
    }
}

void MultiplayerSession::notifyError(const std::string& message) noexcept {
    auto cb = callbacks_.onError;
    if (!cb) return;
    try {
        cb(message);
    } catch (...) {
    }
}

void MultiplayerSession::syncRoomContext() noexcept {
    if (!roomContext_) return;
    if (state_.inRoom && !state_.roomCode.empty()) {
        roomContext_->setRoom(state_.roomCode, state_.voiceToken,
                              activeServerUrl_.empty() ? config_.serverUrl : activeServerUrl_);
    } else {
        roomContext_->clearRoom();
    }
}

void MultiplayerSession::clearRoomContext() noexcept {
    if (roomContext_) {
        roomContext_->clearRoom();
    }
}

void MultiplayerSession::sortPlayersLocked() noexcept {
    std::sort(state_.players.begin(), state_.players.end(),
              [](const xc::protocol::RoomPlayer& a, const xc::protocol::RoomPlayer& b) {
                  return a.info.playerId < b.info.playerId;
              });
}

}  // namespace xc::multiplayer
