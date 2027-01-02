#pragma once
#include <array>
#include <cstdint>
#include <optional>
#include <span>
#include <string_view>

namespace emperor::online {
inline constexpr int protocol = 7;
inline constexpr std::string_view content = "emperor-lion-crane-0.5.0";
enum class Fit { same, olderAccepted, gameTooOld, serverTooOld, different };
using KeyId = std::array<uint8_t, 32>;
struct Report {
    Fit fit;
    KeyId claimedReferee;
    bool compatible() const { return fit == Fit::same || fit == Fit::olderAccepted; }
};
// A report is public, unauthenticated data. Only loopback can supply its own pin.
std::optional<Report> inspect(std::span<const uint8_t> health);
// First frame only. No player name or shared catalogue assumed.
std::array<uint8_t, 64> hello();
} // namespace emperor::online
