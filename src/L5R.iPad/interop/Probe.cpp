// Native host experiment for an isolated local referee. No secrets are
// handed to the test runner or written to disk.
#include "../AppleTransport.hpp"
#include <algorithm>
#include <charconv>
#include <cstdio>
#include <memory>
#include <openssl/err.h>
#include <openssl/rand.h>
#include <openssl/ssl.h>
#include <stdexcept>

#include <vector>

using namespace emperor::online;
namespace {
template <auto Free, class T> auto own(T *ptr) {
    if (!ptr)
        throw std::runtime_error("resource");
    return std::unique_ptr<T, decltype(Free)>(ptr, Free);
}
void check(bool ok) {
    if (!ok)
        throw std::runtime_error("interop");
}

// SealedConnection.KeyId hashes the complete DER SubjectPublicKeyInfo,
// including the algorithm identifier, not just the public-key bits.
bool publicId(X509 *cert, KeyId &id) {
    if (!cert)
        return false;
    unsigned char *der = nullptr;
    int size = i2d_X509_PUBKEY(X509_get_X509_PUBKEY(cert), &der);
    unsigned n = 0;
    bool ok =
        size > 0 && EVP_Digest(der, size, id.data(), &n, EVP_sha256(), nullptr) == 1 && n == id.size();
    OPENSSL_free(der);
    return ok;
}
struct Pin {
    KeyId expected;
    bool rejected = false;
};
int verify(X509_STORE_CTX *chain, void *arg) {
    auto &pin = *static_cast<Pin *>(arg);
    auto cert = X509_STORE_CTX_get0_cert(chain);
    KeyId actual{};
    pin.rejected = !publicId(cert, actual) || actual != pin.expected;
    return !pin.rejected;
}

// OpenSSL has no access to the network. Only encrypted TLS records move
// through the outer WebSocket, even while processing handshake retries.
class Channel {
    Loopback &outer;
    std::unique_ptr<SSL, decltype(&SSL_free)> owner;
    SSL *tls;
    void flush() {
        auto out = SSL_get_wbio(tls);
        std::array<uint8_t, 16384> bytes;
        while (BIO_ctrl_pending(out)) {
            int n = BIO_read(out, bytes.data(), bytes.size());
            check(n > 0);
            outer.send(std::span(bytes).first(n));
        }
    }
    template <class Operation> int run(Operation operation) {
        for (;;) {
            ERR_clear_error();
            int n = operation();
            auto error = n > 0 ? SSL_ERROR_NONE : SSL_get_error(tls, n);
            flush();
            if (n > 0)
                return n;
            check(error == SSL_ERROR_WANT_READ);
            auto bytes = outer.receive();
            check(BIO_write(SSL_get_rbio(tls), bytes.data(), bytes.size()) == int(bytes.size()));
        }
    }

  public:
    Channel(Loopback &outer, SSL_CTX *ctx)
        : outer(outer), owner(own<SSL_free>(SSL_new(ctx))), tls(owner.get()) {
        auto in = own<BIO_free>(BIO_new(BIO_s_mem()));
        auto out = own<BIO_free>(BIO_new(BIO_s_mem()));
        SSL_set_bio(tls, in.release(), out.release());
        run([&] { return SSL_connect(tls); });
        check(SSL_get0_peer_certificate(tls) && SSL_get_verify_result(tls) == X509_V_OK);
    }
    void send(const Packet &body) {
        std::array<uint8_t, 70> frame{0x82, 0x80 | 64};
        check(RAND_bytes(frame.data() + 2, 4) == 1);
        for (size_t i = 0; i < body.size(); ++i)
            frame[6 + i] = body[i] ^ frame[2 + i % 4];
        check(run([&] { return SSL_write(tls, frame.data(), frame.size()); }) == frame.size());
    }
    std::vector<uint8_t> packet() {
        auto read = [&](std::span<uint8_t> dest) {
            while (!dest.empty()) {
                int n = run([&] { return SSL_read(tls, dest.data(), dest.size()); });
                dest = dest.subspan(n);
            }
        };
        std::array<uint8_t, 2> head{};
        read(head);
        check(head[0] == 0x82 && head[1] <= 126);
        size_t length = head[1];
        if (length == 126) {
            read(head);
            length = head[0] * 256 + head[1];
            check(length >= 126);
        }
        check(length && length <= 4096 && length % 64 == 0);
        std::vector<uint8_t> body(length);
        read(body);
        return body;
    }
    Deal next(std::string_view room, const Deal *before = nullptr) {
        for (int i = 0; i < 8; i++) {
            auto body = packet();
            // Room presence updates are a separate message kind and never drive a reveal.
            if (before && body[0] == 0 && body[1] == 1)
                continue;

            auto next = readDeal(body, room, before);
            check(next.has_value());
            if (before && *before == *next)
                continue;
            return *next;
        }
        throw std::runtime_error("Expected deal");
    }
};

std::string label(std::string_view purpose, const Seat &seat) {
    return "l5r deal v1|" + std::string(purpose) + "|" + seat.room + "|" + std::to_string(seat.player) +
           "|";
}
Contribution commitment(const Seat &seat, const Contribution &value) {
    auto data = label("commitment", seat);
    data.append(reinterpret_cast<const char *>(value.data()), value.size());
    Contribution digest{};
    unsigned length = 0;
    check(EVP_Digest(data.data(), data.size(), digest.data(), &length, EVP_sha256(), nullptr) == 1 &&
          length == digest.size());
    return digest;
}

class Device {
    std::unique_ptr<SSL_CTX, decltype(&SSL_CTX_free)> ctx =
        own<SSL_CTX_free>(SSL_CTX_new(TLS_client_method()));

  public:
    KeyId id{};
    Device() {
        auto key = own<EVP_PKEY_free>(EVP_PKEY_Q_keygen(nullptr, nullptr, "EC", "prime256v1"));
        auto cert = own<X509_free>(X509_new());
        check(X509_set_version(cert.get(), 2) == 1 &&
              ASN1_INTEGER_set(X509_get_serialNumber(cert.get()), 1) == 1);
        auto name = X509_get_subject_name(cert.get());
        check(X509_NAME_add_entry_by_txt(name, "CN", MBSTRING_ASC, (const unsigned char *)"l5r", -1, -1,
                                         0) == 1);
        check(X509_set_issuer_name(cert.get(), name) == 1 && X509_set_pubkey(cert.get(), key.get()) == 1);
        check(X509_gmtime_adj(X509_getm_notBefore(cert.get()), -60) &&
              X509_gmtime_adj(X509_getm_notAfter(cert.get()), 3600));
        check(X509_sign(cert.get(), key.get(), EVP_sha256()) > 0);
        check(publicId(cert.get(), id));
        check(SSL_CTX_set_min_proto_version(ctx.get(), TLS1_2_VERSION) == 1);
        SSL_CTX_set_options(ctx.get(), SSL_OP_NO_RENEGOTIATION | SSL_OP_NO_TICKET);
        SSL_CTX_set_session_cache_mode(ctx.get(), SSL_SESS_CACHE_OFF);
        SSL_CTX_set_verify(ctx.get(), SSL_VERIFY_PEER, nullptr);

        check(SSL_CTX_use_certificate(ctx.get(), cert.get()) == 1 &&
              SSL_CTX_use_PrivateKey(ctx.get(), key.get()) == 1);
    }

    Contribution value(const Seat &seat) const {
        // FairDeal.PlayerValue uses the DER PKCS#8 device key as the HMAC key.
        auto info = own<PKCS8_PRIV_KEY_INFO_free>(EVP_PKEY2PKCS8(SSL_CTX_get0_privatekey(ctx.get())));
        unsigned char *der = nullptr;
        auto input = label("value", seat);
        int size = i2d_PKCS8_PRIV_KEY_INFO(info.get(), &der);
        check(size > 0);
        Contribution result{};
        size_t n = 0;
        auto ok = EVP_Q_mac(nullptr, "HMAC", nullptr, "SHA256", nullptr, der, size,
                            reinterpret_cast<const unsigned char *>(input.data()), input.size(),
                            result.data(), result.size(), &n);
        OPENSSL_clear_free(der, size);
        check(ok && n == result.size());
        return result;
    }
    Channel connect(Loopback &outer, const Seat &seat, Pin &pin) {
        outer.connect(seat);
        SSL_CTX_set_cert_verify_callback(ctx.get(), verify, &pin);
        Channel channel(outer, ctx.get());
        channel.send(hello());
        return channel;
    }
};

Pin trustedLoopback(Loopback &transport) {
    auto report = inspect(transport.health());
    check(report && report->compatible());
    return Pin{report->claimedReferee};
}

void exercise(uint16_t port) {
    Device first, second;
    auto creator = std::make_unique<Loopback>(port);
    auto pin = trustedLoopback(*creator);
    auto seat = creator->reserve(first.id);

    Loopback joiner(port);
    check(trustedLoopback(joiner).expected == pin.expected);
    auto guest = joiner.reserve(second.id, seat.room);
    auto b = second.connect(joiner, guest, pin);
    auto two = b.next(guest.room);
    auto x = first.value(seat), y = second.value(guest);
    auto left = commitment(seat, x), right = commitment(guest, y);
    {
        auto a = first.connect(*creator, seat, pin);
        auto one = a.next(seat.room);
        check(one == two && !one.commitments[0] && !one.commitments[1]);
        puts("PASS native create, join and matching referee commitment");
        a.send(commit(left));
        one = a.next(seat.room, &one);
        check(one.commitments[0] == hexString(left) && !one.commitments[1]);
        b.send(commit(right));
        one = a.next(seat.room, &one);
        two = b.next(guest.room, &two);
        two = b.next(guest.room, &two);
        check(one == two && two.commitments[0] == hexString(left) &&
              two.commitments[1] == hexString(right));
        puts("PASS both seats agreed on all commitments before reveal");
    }
    creator.reset(); // Close the first outer socket before recovering this seat.
    {
        Loopback reconnect(port);
        check(trustedLoopback(reconnect).expected == pin.expected);
        auto a = first.connect(reconnect, seat, pin);
        auto one = a.next(seat.room);
        check(one == two && !one.values && first.value(seat) == x);
        puts("PASS interrupted seat restored commitments on a fresh connection");
        a.send(reveal(x, false));
        b.send(reveal(y, true));
        one = a.next(seat.room, &one);
        two = b.next(guest.room, &two);
        check(one == two && one.values && commitment(seat, one.values->at(0)) == left &&
              commitment(guest, one.values->at(1)) == right);
        puts("PASS both player reveals verified after reconnect");
    }
    Loopback negative(port);
    Pin wrong = pin;
    wrong.expected[0] ^= 1;
    try {
        auto rejected = first.connect(negative, seat, wrong);
        rejected.next(seat.room);
    } catch (const std::runtime_error &) {
        if (wrong.rejected) {
            puts("PASS rejected different referee");
            return;
        }
        throw;
    }
    throw std::runtime_error("Expected a refusal");
}
} // namespace
// Only synthetic frames from Core are fed to this path.
void checkFixtures() {
    std::vector<uint8_t> data(4096);
    data.resize(fread(data.data(), 1, data.size(), stdin));
    check(!data.empty() && data.size() < 4096);
    const std::string room = "ABCDEFGH";
    auto valid = readDeal(data, room);
    check(valid && !valid->values && !valid->commitments[0]);
    check(!readDeal(data, "ABCDEFGJ"));
    for (size_t i = 0; i < data.size(); i++)
        check(!readDeal(std::span(data).first(i), room));
    data.back() ^= 1;
    check(!readDeal(data, room));
    data.back() ^= 1;
    data[3] ^= 1;
    check(!readDeal(data, room));
    puts("PASS rejected truncated, corrupted and wrong-room deals");
}
int main(int argc, char **argv) try {
    check(argc == 2);
    std::string_view arg = argv[1];
    if (arg == "--check-deal") {
        checkFixtures();
        return 0;
    }
    if (arg == "--fixture") {
        Contribution sample{};
        for (int i = 0; i < 32; i++)
            sample[i] = i;
        for (auto body : {hello(), commit(sample), reveal(sample, true), reveal(sample, false)})
            check(fwrite(body.data(), 1, body.size(), stdout) == body.size());
        return 0;
    }
    uint16_t port{};
    auto result = std::from_chars(arg.data(), arg.data() + arg.size(), port);
    check(result.ec == std::errc{} && result.ptr == arg.data() + arg.size() && port);
    exercise(port);
    return 0;
} catch (...) {
    fprintf(stderr, "Native session experiment failed.\n");
    return 1;
}
