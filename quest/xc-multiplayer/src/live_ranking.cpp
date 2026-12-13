#include "xc/multiplayer/live_ranking.hpp"

#include <algorithm>
#include <iomanip>
#include <sstream>
#include <utility>

namespace xc::multiplayer {
namespace {

/// Longest player name shown, in bytes; longer names end in an ellipsis (as on PC).
constexpr std::size_t kMaxPlayerNameChars = 16;
constexpr const char* kHeader = "<color=#00E5FF>XC</color> Live\n";
constexpr const char* kHighlightOpen = "<color=#00E5FF>";
constexpr const char* kHighlightClose = "</color>";
/// Zero-width space: placed before '<' it stops TextMeshPro from parsing a tag.
constexpr const char* kZeroWidthSpace = "\xE2\x80\x8B";
constexpr double kBasisPointsPerPercent = 100.0;

std::string shortenName(const std::string& name) {
    if (name.size() <= kMaxPlayerNameChars) return name;
    return name.substr(0, kMaxPlayerNameChars - 1) + "…";
}

}  // namespace

std::string escapeRichText(const std::string& raw) {
    std::string out;
    out.reserve(raw.size());
    for (char c : raw) {
        if (c == '<') out += kZeroWidthSpace;
        out.push_back(c);
    }
    return out;
}

std::string formatLiveRanking(std::vector<LiveRankingRow> rows) {
    // Stable, so players without a score keep their order from one refresh to the next.
    std::stable_sort(rows.begin(), rows.end(),
                     [](const LiveRankingRow& a, const LiveRankingRow& b) { return a.score > b.score; });

    std::ostringstream text;
    text << kHeader;
    for (std::size_t i = 0; i < rows.size(); ++i) {
        const LiveRankingRow& row = rows[i];
        const std::string safeName = escapeRichText(shortenName(row.name));
        text << (i + 1) << ". ";
        if (row.highlighted) {
            text << kHighlightOpen << safeName << kHighlightClose;
        } else {
            text << safeName;
        }
        if (!row.hasScore) {
            text << "  –\n";
            continue;
        }
        text << "  " << row.score << "  " << std::fixed << std::setprecision(1)
             << static_cast<double>(row.accuracyBasisPoints) / kBasisPointsPerPercent << "%  " << row.combo
             << "x\n";
    }
    return text.str();
}

std::vector<LiveRankingRow> sampleLiveRankingRows() {
    return {
        LiveRankingRow{"You", 412350, 9480, 187, true, true},
        LiveRankingRow{"Player 2", 398120, 9215, 64, true, false},
        LiveRankingRow{"Player 3", -1, 10000, 0, false, false},
    };
}

}  // namespace xc::multiplayer
