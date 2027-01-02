#import <MetalKit/MetalKit.h>
#import <QuartzCore/QuartzCore.h>
#if TARGET_OS_OSX
#import <AppKit/AppKit.h>
#else
#import <UIKit/UIKit.h>
#endif
#include "Table.hpp"
#include <algorithm>
#include <cmath>
using namespace emperor;
using F4 = simd_float4;
struct Draw {
    F4 rect, pose, view, viewport, fire;
};

static void requireResource(id value, NSError *error) {
    if (!value) {
        NSLog(@"Table resource unavailable: %@", error);
        abort();
    }
}

@interface Surface : MTKView <MTKViewDelegate> {
    Table table;
    id<MTLCommandQueue> queue;
    id<MTLRenderPipelineState> pipeline;
    NSMutableArray<id<MTLTexture>> *textures;
    double previous;
}
- (instancetype)initWithFrame:(CGRect)frame;
- (void)pauseTable:(BOOL)pause;
#if TARGET_OS_OSX
- (void)capture:(NSString *)directory;
#endif
@end

@implementation Surface
- (instancetype)initWithFrame:(CGRect)frame {
    if (!(self = [super initWithFrame:frame device:MTLCreateSystemDefaultDevice()]))
        return nil;
    queue = [self.device newCommandQueue];
    requireResource(queue, nil);
    NSError *error = nil;
    NSBundle *bundle = NSBundle.mainBundle;
    NSString *source = [NSString stringWithContentsOfURL:[bundle URLForResource:@"Table"
                                                                  withExtension:@"msl"]
                                                encoding:NSUTF8StringEncoding
                                                   error:&error];
    requireResource(source, error);
    id<MTLLibrary> lib = [self.device newLibraryWithSource:source options:nil error:&error];
    requireResource(lib, error);
    auto desc = [MTLRenderPipelineDescriptor new];
    desc.vertexFunction = [lib newFunctionWithName:@"tabletop"];
    desc.fragmentFunction = [lib newFunctionWithName:@"silk"];
    auto color = desc.colorAttachments[0];
    color.pixelFormat = self.colorPixelFormat;
    color.blendingEnabled = YES;
    color.sourceAlphaBlendFactor = MTLBlendFactorOne;
    color.destinationAlphaBlendFactor = MTLBlendFactorOneMinusSourceAlpha;
    color.sourceRGBBlendFactor = MTLBlendFactorSourceAlpha;
    color.destinationRGBBlendFactor = MTLBlendFactorOneMinusSourceAlpha;
    pipeline = [self.device newRenderPipelineStateWithDescriptor:desc error:&error];
    requireResource(pipeline, error);
    auto loader = [[MTKTextureLoader alloc] initWithDevice:self.device];
    textures = [NSMutableArray array];
    auto load = [&](NSString *name, NSString *ext) {
        NSURL *url = [bundle URLForResource:name withExtension:ext];
        requireResource(url, nil);
        auto texture = [loader newTextureWithContentsOfURL:url
                                                   options:@{
                                                       MTKTextureLoaderOptionSRGB : @NO,
                                                       MTKTextureLoaderOptionGenerateMipmaps : @YES
                                                   }
                                                     error:&error];
        requireResource(texture, error);
        [textures addObject:texture];
    };
    load(@"approved-fortress-hall-b3", @"png");
    load(@"navy-mat-v4", @"png");
    for (auto &card : table.cards) {
        NSString *name = [NSString stringWithUTF8String:card.image.data()];
        load(name, [name hasSuffix:@"back"] ? @"png" : @"jpg");
    }
    self.preferredFramesPerSecond = 60;
    self.delegate = self;
    return self;
}

- (void)render:(MTLRenderPassDescriptor *)pass buffer:(id<MTLCommandBuffer>)buffer size:(CGSize)size {
    auto enc = [buffer renderCommandEncoderWithDescriptor:pass];
    [enc setRenderPipelineState:pipeline];
    float aspect = size.width / size.height;
    float age = table.fireTime, t = std::min(1.f, age / .36f);
    auto from = table.fireStart, to = table.fireEnd;
    Draw d{};
    d.viewport = {(float)size.width, (float)size.height, to.x - from.x, to.y - from.y};
    d.fire = {from.x + (to.x - from.x) * t, from.y + (to.y - from.y) * t - 64 * std::sin(t * 3.14159f), age,
              std::clamp(1.5f - age * 2, 0.f, 1.f)};
    auto draw = [&](int texture, int kind, F4 rect, F4 pose, float dim = 1, bool selected = false) {
        d.rect = rect;
        d.pose = pose;
        d.view = {aspect, float(kind), float(selected), dim};
        [enc setVertexBytes:&d length:sizeof(d) atIndex:0];
        [enc setFragmentBytes:&d length:sizeof(d) atIndex:0];
        [enc setFragmentTexture:textures[texture] atIndex:0];
        [enc drawPrimitives:MTLPrimitiveTypeTriangle
                vertexStart:0
                vertexCount:kind == 3 ? 36 : 6
              instanceCount:kind == 4 ? 88 : 1];
    };
    float dim = table.focus >= 0 ? .32f : 1;
    draw(0, 0, F4{0, 0, aspect * 1000, 1000}, F4{0, 0, 0, 1}, dim);
    draw(1, 1, F4{0, 24, aspect * 1060, 960}, F4{0, 0, 0, 1}, dim);
    for (int i : table.order) {
        auto a = table.cards[i].shown;
        float spread = 20 + .28f * a.z;
        draw(1, 2, F4{a.p.x + 4 + a.z * .18f, a.p.y + 7 + a.z * .28f, width + spread, height + spread},
             F4{a.angle, 0, a.z, a.scale});
        draw(i + 2, 3, F4{a.p.x, a.p.y, width, height}, F4{a.angle, a.z, a.tilt, a.scale},
             a.scale > 1 ? 1 : dim, table.selected == i);
    }
    if (age < .91f && table.focus < 0)
        draw(1, 4, F4{}, F4{});
    [enc endEncoding];
}
- (void)drawInMTKView:(MTKView *)view {
    @autoreleasepool {
        auto pass = self.currentRenderPassDescriptor;
        auto drawable = self.currentDrawable;
        if (!pass || !drawable)
            return;
        double now = CACurrentMediaTime();
#if TARGET_OS_OSX
        table.reduced = NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceMotion;
#else
        table.reduced = UIAccessibilityIsReduceMotionEnabled();
#endif
        table.tick(std::min(.05, now - previous));
        previous = now;
        auto buffer = [queue commandBuffer];
        [self render:pass buffer:buffer size:self.drawableSize];
        [buffer presentDrawable:drawable];
        [buffer commit];
    }
}
- (void)mtkView:(MTKView *)view drawableSizeWillChange:(CGSize)size {
    table.cancel();
}
- (void)pauseTable:(BOOL)pause {
    table.cancel();
    table.focus = -1;
    table.selected = -1;
    table.fireTime = 2;
    self.paused = pause;
    self.hidden = pause;
}
- (emperor::Point)point:(CGPoint)p {
    CGSize size = self.bounds.size;
    return {float((p.x - size.width / 2) * 1000 / size.height),
            float((p.y - size.height / 2) * 1000 / size.height)};
}
#if TARGET_OS_OSX
- (BOOL)isFlipped {
    return YES;
}
- (BOOL)acceptsFirstResponder {
    return YES;
}
- (emperor::Point)mouse:(NSEvent *)event {
    return [self point:[self convertPoint:event.locationInWindow fromView:nil]];
}
- (void)mouseDown:(NSEvent *)e {
    table.down([self mouse:e]);
}
- (void)mouseDragged:(NSEvent *)e {
    table.move([self mouse:e]);
}
- (void)mouseUp:(NSEvent *)e {
    table.up([self mouse:e]);
}
- (void)cancelOperation:(id)sender {
    table.cancel();
    table.focus = -1;
}
- (void)capture:(NSString *)directory {
    auto desc = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:self.colorPixelFormat
                                                                   width:1440
                                                                  height:1080
                                                               mipmapped:NO];
    desc.usage = MTLTextureUsageRenderTarget;
    desc.storageMode = MTLStorageModeShared;
    auto target = [self.device newTextureWithDescriptor:desc];
    auto pass = [MTLRenderPassDescriptor renderPassDescriptor];
    pass.colorAttachments[0].texture = target;
    pass.colorAttachments[0].storeAction = MTLStoreActionStore;
    auto save = [&](NSString *name) {
        auto buffer = [queue commandBuffer];
        [self render:pass buffer:buffer size:CGSizeMake(1440, 1080)];
        [buffer commit];
        [buffer waitUntilCompleted];
        requireResource(buffer.error ? nil : target, buffer.error);
        auto bitmap = [[NSBitmapImageRep alloc] initWithBitmapDataPlanes:nullptr
                                                              pixelsWide:1440
                                                              pixelsHigh:1080
                                                           bitsPerSample:8
                                                         samplesPerPixel:4
                                                                hasAlpha:YES
                                                                isPlanar:NO
                                                          colorSpaceName:NSDeviceRGBColorSpace
                                                            bitmapFormat:NSBitmapFormatAlphaNonpremultiplied
                                                             bytesPerRow:5760
                                                            bitsPerPixel:32];
        [target getBytes:bitmap.bitmapData
             bytesPerRow:5760
              fromRegion:MTLRegionMake2D(0, 0, 1440, 1080)
             mipmapLevel:0];
        auto pixels = bitmap.bitmapData;
        for (int i = 0; i < 1440 * 1080; i++)
            std::swap(pixels[i * 4], pixels[i * 4 + 2]);
        if (![[bitmap representationUsingType:NSBitmapImageFileTypePNG properties:@{}]
                writeToFile:[directory stringByAppendingPathComponent:name]
                 atomically:YES])
            abort();
    };
    save(@"table.png");
    table.down({222, -40});
    table.up({222, -40});
    table.tick(.22);
    save(@"trail.png");
    table.tick(.27);
    save(@"fire.png");
    table.tick(1);
    table.down(project(table.cards[11].home.p));
    table.move({-240, 190});
    table.tick(.2);
    save(@"lift.png");
    table.cancel();
    table.tick(1);
    table.down(project(table.cards[5].home.p));
    table.tick(.55);
    save(@"stack.png");
}
#else
- (void)touchesBegan:(NSSet<UITouch *> *)s withEvent:(UIEvent *)e {
    table.down([self point:[s.anyObject locationInView:self]]);
}
- (void)touchesMoved:(NSSet<UITouch *> *)s withEvent:(UIEvent *)e {
    table.move([self point:[s.anyObject locationInView:self]]);
}
- (void)touchesEnded:(NSSet<UITouch *> *)s withEvent:(UIEvent *)e {
    table.up([self point:[s.anyObject locationInView:self]]);
}
- (void)touchesCancelled:(NSSet<UITouch *> *)s withEvent:(UIEvent *)e {
    table.cancel();
    table.focus = -1;
}
#endif
@end

#if TARGET_OS_OSX
@interface App : NSObject <NSApplicationDelegate>
@property(strong) NSWindow *window;
@end
@implementation App
- (void)applicationDidFinishLaunching:(NSNotification *)note {
    CGRect frame = CGRectMake(0, 0, 1100, 825);
    auto view = [[Surface alloc] initWithFrame:frame];
    NSArray *args = NSProcessInfo.processInfo.arguments;
    if (args.count == 3 && [args[1] isEqualToString:@"--capture"]) {
        [view capture:args[2]];
        [NSApp terminate:nil];
        return;
    }
    self.window = [[NSWindow alloc]
        initWithContentRect:frame
                  styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskResizable
                    backing:NSBackingStoreBuffered
                      defer:NO];
    self.window.contentAspectRatio = frame.size;
    self.window.title = @"Emperor";
    self.window.contentView = view;
    [self.window center];
    [self.window makeKeyAndOrderFront:nil];
    [self.window makeFirstResponder:view];
    [NSApp activate];
}
- (void)applicationWillResignActive:(NSNotification *)note {
    [(Surface *)self.window.contentView pauseTable:YES];
}
- (void)applicationDidBecomeActive:(NSNotification *)note {
    [(Surface *)self.window.contentView pauseTable:NO];
}
- (BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication *)app {
    return YES;
}
@end
int main() {
    @autoreleasepool {
        auto app = [NSApplication sharedApplication];
        __attribute__((objc_precise_lifetime)) App *delegate = [App new];
        app.delegate = delegate;
        [app setActivationPolicy:NSApplicationActivationPolicyRegular];
        [app run];
        return 0;
    }
}
#else
@interface App : UIResponder <UIApplicationDelegate>
@property(nonatomic, strong) UIWindow *window;
@end
@implementation App
- (BOOL)application:(UIApplication *)app didFinishLaunchingWithOptions:(NSDictionary *)options {
    self.window = [[UIWindow alloc] initWithFrame:UIScreen.mainScreen.bounds];
    auto controller = [UIViewController new];
    controller.view = [[Surface alloc] initWithFrame:self.window.bounds];
    self.window.rootViewController = controller;
    [self.window makeKeyAndVisible];
    return YES;
}
- (void)applicationWillResignActive:(UIApplication *)app {
    [(Surface *)self.window.rootViewController.view pauseTable:YES];
}
- (void)applicationDidBecomeActive:(UIApplication *)app {
    [(Surface *)self.window.rootViewController.view pauseTable:NO];
}
@end
int main(int argc, char **argv) {
    @autoreleasepool {
        return UIApplicationMain(argc, argv, nil, NSStringFromClass(App.class));
    }
}
#endif
