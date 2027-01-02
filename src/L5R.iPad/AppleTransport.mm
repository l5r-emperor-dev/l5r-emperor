#include "AppleTransport.hpp"
#import <Foundation/Foundation.h>
#include <stdexcept>

@interface LocalOnly : NSObject <NSURLSessionTaskDelegate>
@end
@implementation LocalOnly
- (void)URLSession:(NSURLSession *)session
                          task:(NSURLSessionTask *)task
    willPerformHTTPRedirection:(NSHTTPURLResponse *)response
                    newRequest:(NSURLRequest *)request
             completionHandler:(void (^)(NSURLRequest *))completion {
    completion(nil);
}
@end

namespace emperor::online {
namespace {
void check(bool ok) {
    if (!ok)
        throw std::runtime_error("Local transport failed");
}
void waitFor(dispatch_semaphore_t done) {
    check(dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 10 * NSEC_PER_SEC)) == 0);
}
std::vector<uint8_t> copyBytes(NSData *data) {
    check(data.length && data.length <= 65536);
    auto p = static_cast<const uint8_t *>(data.bytes);
    return {p, p + data.length};
}
NSString *ascii(std::string_view s) {
    return [[NSString alloc] initWithBytes:s.data() length:s.size() encoding:NSASCIIStringEncoding];
}
} // namespace
struct Loopback::Impl {
    NSURLSession *session;
    NSURLSessionWebSocketTask *socket;
    uint16_t port;
    explicit Impl(uint16_t p) : port(p) {
        check(p > 0);
        auto config = [NSURLSessionConfiguration ephemeralSessionConfiguration];
        config.URLCache = nil;
        config.HTTPCookieStorage = nil;
        config.URLCredentialStorage = nil;
        config.timeoutIntervalForResource = 15;
        session = [NSURLSession sessionWithConfiguration:config delegate:[LocalOnly new] delegateQueue:nil];
    }
    ~Impl() { [session invalidateAndCancel]; }
    NSMutableURLRequest *request(NSString *path, bool ws = false) {
        auto url =
            [NSURL URLWithString:[NSString stringWithFormat:@"%@://127.0.0.1:%u/%@", ws ? @"ws" : @"http",
                                                            unsigned(port), path]];
        return [NSMutableURLRequest requestWithURL:url];
    }
    std::vector<uint8_t> fetch(NSURLRequest *request) {
        auto done = dispatch_semaphore_create(0);
        __block NSData *answer = nil;
        auto task = [session dataTaskWithRequest:request
                               completionHandler:^(NSData *data, NSURLResponse *response, NSError *error) {
                                 auto status = ((NSHTTPURLResponse *)response).statusCode;
                                 if (!error && (status == 200 || status == 201))
                                     answer = data;
                                 dispatch_semaphore_signal(done);
                               }];
        [task resume];
        waitFor(done);
        return copyBytes(answer);
    }
};
Loopback::Loopback(uint16_t port) : impl(std::make_unique<Impl>(port)) {}
Loopback::~Loopback() = default;
std::vector<uint8_t> Loopback::health() { return impl->fetch(impl->request(@"health")); }
Seat Loopback::reserve(KeyId device, std::string_view room) {
    check(room.empty() ||
          (room.size() == 8 && room.find_first_not_of("ABCDEFGHJKLMNPQRSTUVWXYZ23456789") == room.npos));
    auto req =
        impl->request(room.empty() ? @"rooms" : [NSString stringWithFormat:@"rooms/%@/join", ascii(room)]);
    req.HTTPMethod = @"POST";
    auto key = [NSMutableString string];
    for (auto b : device)
        [key appendFormat:@"%02x", unsigned(b)];
    [req setValue:key forHTTPHeaderField:@"X-L5R-Device"];
    [req setValue:@(protocol).stringValue forHTTPHeaderField:@"X-L5R-Protocol"];
    [req setValue:ascii(content) forHTTPHeaderField:@"X-L5R-Content"];
    auto seat = reservation(impl->fetch(req));
    check(seat && seat->player == int(!room.empty()) && (room.empty() || seat->room == room));
    return *seat;
}
void Loopback::connect(const Seat &seat) {
    auto req = impl->request([NSString stringWithFormat:@"rooms/%@/sealed", ascii(seat.room)], true);
    [req setValue:[@"Bearer " stringByAppendingString:ascii(seat.token)]
        forHTTPHeaderField:@"Authorization"];
    impl->socket = [impl->session webSocketTaskWithRequest:req];
    impl->socket.maximumMessageSize = 65536;
    [impl->socket resume];
}
void Loopback::send(std::span<const uint8_t> bytes) {
    auto done = dispatch_semaphore_create(0);
    __block bool ok = false;
    auto message = [[NSURLSessionWebSocketMessage alloc] initWithData:[NSData dataWithBytes:bytes.data()
                                                                                     length:bytes.size()]];
    [impl->socket sendMessage:message
            completionHandler:^(NSError *error) {
              ok = !error;
              dispatch_semaphore_signal(done);
            }];
    waitFor(done);
    check(ok);
}
std::vector<uint8_t> Loopback::receive() {
    auto done = dispatch_semaphore_create(0);
    __block NSData *data = nil;
    [impl->socket
        receiveMessageWithCompletionHandler:^(NSURLSessionWebSocketMessage *message, NSError *error) {
          if (!error && message.type == NSURLSessionWebSocketMessageTypeData)
              data = message.data;
          dispatch_semaphore_signal(done);
        }];
    waitFor(done);
    return copyBytes(data);
}
} // namespace emperor::online
