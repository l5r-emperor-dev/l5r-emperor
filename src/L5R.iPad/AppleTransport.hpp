#pragma once
#include "Session.hpp"
#include <memory>
#include <vector>

namespace emperor::online {
// A blocking adapter for a dedicated worker. The only allowed endpoint is
// the disposable test referee on the local loopback interface.
class Loopback {
    struct Impl;
    std::unique_ptr<Impl> impl;

  public:
    explicit Loopback(uint16_t port);
    ~Loopback();
    std::vector<uint8_t> health();
    Seat reserve(KeyId device, std::string_view room = {});
    void connect(const Seat &seat);
    void send(std::span<const uint8_t> bytes);
    std::vector<uint8_t> receive();
};
} // namespace emperor::online
