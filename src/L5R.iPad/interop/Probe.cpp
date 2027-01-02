// Host-only, one-shot compatibility test. The harness owns the loopback
// WebSocket. After exchanging the report and public id, stdin/stdout
// carry only TLS records. The private device key lives for one attempt.
#include "../Session.hpp"
#include <algorithm>
#include <memory>
#include <openssl/rand.h>
#include <openssl/ssl.h>
#include <stdexcept>
#include <unistd.h>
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

void sendHello(SSL *tls) {
    const auto body = hello();
    std::array<uint8_t, 70> frame{0x82, 0x80 | 64};
    check(RAND_bytes(frame.data() + 2, 4) == 1);
    for (size_t i = 0; i < body.size(); i++)
        frame[6 + i] = body[i] ^ frame[2 + i % 4];
    check(SSL_write(tls, frame.data(), frame.size()) == frame.size());
}

// Read one unfragmented binary reply. No game view is consumed or shown.
void expectReply(SSL *tls) {
    auto read = [&](std::span<uint8_t> dest) {
        while (!dest.empty()) {
            auto n = SSL_read(tls, dest.data(), dest.size());
            check(n > 0);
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
    }
    check(length && length % 64 == 0);
    std::vector<uint8_t> body(length);
    read(body);
    // Initial v7 object, catalogue fallback. Walk the field names to its type.
    check(body[0] == 0 && body[1] == 0 && body[2] == 16 && body[3] > 0 && body[3] < 128);
    size_t i = 4;
    auto word = [&]() {
        auto tag = body.at(i++);
        if (tag >= 128)
            return int(tag) - 128;
        check(tag == 6);
        auto lo = body.at(i++), hi = body.at(i++);
        check(lo >= 128 && hi < 128);
        return int(lo - 128) + 128 * hi;
    };
    check(word() == 779);
    for (int n = 1; n < body[3]; n++)
        word();
    auto kind = word();
    check(kind == 401 || kind == 403); // deal or room
}
} // namespace
int main(int argc, char **argv) try {
    auto body = hello();
    if (argc == 2 && std::string_view(argv[1]) == "--fixture") {
        check(fwrite(body.data(), 1, body.size(), stdout) == body.size());
        return 0;
    }
    std::array<uint8_t, 325> bytes{};
    check(fread(bytes.data(), 1, bytes.size(), stdin) == bytes.size());
    auto report = inspect(bytes);
    check(report && report->compatible());
    Pin pin{report->claimedReferee};
    auto key = own<EVP_PKEY_free>(EVP_PKEY_Q_keygen(nullptr, nullptr, "EC", "prime256v1"));
    auto cert = own<X509_free>(X509_new());
    check(X509_set_version(cert.get(), 2) == 1 &&
          ASN1_INTEGER_set(X509_get_serialNumber(cert.get()), 1) == 1);
    auto name = X509_get_subject_name(cert.get());
    check(X509_NAME_add_entry_by_txt(name, "CN", MBSTRING_ASC, (const unsigned char *)"l5r", -1, -1, 0) ==
          1);
    check(X509_set_issuer_name(cert.get(), name) == 1 && X509_set_pubkey(cert.get(), key.get()) == 1);
    check(X509_gmtime_adj(X509_getm_notBefore(cert.get()), -60) &&
          X509_gmtime_adj(X509_getm_notAfter(cert.get()), 3600));
    check(X509_sign(cert.get(), key.get(), EVP_sha256()) > 0);
    KeyId id{};
    check(publicId(cert.get(), id));
    check(fwrite(id.data(), 1, id.size(), stdout) == id.size() && fflush(stdout) == 0);

    auto ctx = own<SSL_CTX_free>(SSL_CTX_new(TLS_client_method()));
    check(SSL_CTX_set_min_proto_version(ctx.get(), TLS1_2_VERSION) == 1);
    SSL_CTX_set_options(ctx.get(), SSL_OP_NO_RENEGOTIATION | SSL_OP_NO_TICKET);
    SSL_CTX_set_session_cache_mode(ctx.get(), SSL_SESS_CACHE_OFF);
    SSL_CTX_set_verify(ctx.get(), SSL_VERIFY_PEER, nullptr);
    SSL_CTX_set_cert_verify_callback(ctx.get(), verify, &pin);
    check(SSL_CTX_use_certificate(ctx.get(), cert.get()) == 1 &&
          SSL_CTX_use_PrivateKey(ctx.get(), key.get()) == 1);
    auto tls = own<SSL_free>(SSL_new(ctx.get()));
    SSL_set_bio(tls.get(), BIO_new_fd(STDIN_FILENO, BIO_NOCLOSE), BIO_new_fd(STDOUT_FILENO, BIO_NOCLOSE));
    if (SSL_connect(tls.get()) != 1)
        return pin.rejected ? 3 : 1;
    check(SSL_get0_peer_certificate(tls.get()) && SSL_get_verify_result(tls.get()) == X509_V_OK);
    sendHello(tls.get());
    expectReply(tls.get());
    return 0;
} catch (...) {
    return 1;
}
