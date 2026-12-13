#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace xc::multiplayer {

/// One player's line in the live ranking of a round.
struct LiveRankingRow {
    std::string name;
    int32_t score = -1;
    uint16_t accuracyBasisPoints = 10000;
    int32_t combo = 0;
    /// False until the player's first score arrived; the row then shows a dash.
    bool hasScore = false;
    /// The local player, or the watched player while spectating.
    bool highlighted = false;
};

/// Keeps TextMeshPro from reading a player name as a rich text tag.
std::string escapeRichText(const std::string& raw);

/// Text of the live ranking (rank, name, score, accuracy, combo) as TextMeshPro rich text,
/// best score first. Shared by the floating panel and the Qounters++ text source, and the
/// same text as LiveRanking.Build on PC.
std::string formatLiveRanking(std::vector<LiveRankingRow> rows);

/// Made-up rows for places that show the ranking outside a round (Qounters++ settings).
std::vector<LiveRankingRow> sampleLiveRankingRows();

}  // namespace xc::multiplayer
