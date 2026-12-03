#import <Foundation/Foundation.h>
#import <AppKit/AppKit.h>
#import <CoreGraphics/CoreGraphics.h>
#import "VirtualDisplayPrivate.h"
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static volatile sig_atomic_t stopped = 0;
static void stop_handler(int sig) { (void)sig; stopped = 1; }

static BOOL active(CGDirectDisplayID target) {
    uint32_t count = 0;
    if (CGGetActiveDisplayList(0, NULL, &count) != kCGErrorSuccess || count == 0) return NO;
    CGDirectDisplayID *ids = calloc(count, sizeof(*ids));
    if (!ids) return NO;
    uint32_t actual = 0;
    BOOL found = NO;
    if (CGGetActiveDisplayList(count, ids, &actual) == kCGErrorSuccess) {
        for (uint32_t i = 0; i < actual; i++) if (ids[i] == target) { found = YES; break; }
    }
    free(ids);
    return found;
}

static BOOL desired_geometry(CGDirectDisplayID ident) {
    CGRect b = CGDisplayBounds(ident);
    return b.size.width == 1920 && b.size.height == 462 &&
        CGDisplayPixelsWide(ident) == 1920 && CGDisplayPixelsHigh(ident) == 462;
}

// Called only for the newly created display, and never for the main display.
static BOOL select_desired_mode(CGDirectDisplayID ident) {
    if (CGDisplayIsMain(ident)) return NO;
    CFArrayRef modes = CGDisplayCopyAllDisplayModes(ident, NULL);
    if (!modes) return NO;
    BOOL attempted = NO;
    for (CFIndex i = 0; i < CFArrayGetCount(modes); i++) {
        CGDisplayModeRef m = (CGDisplayModeRef)CFArrayGetValueAtIndex(modes, i);
        double hz = CGDisplayModeGetRefreshRate(m);
        if (CGDisplayModeGetWidth(m) == 1920 && CGDisplayModeGetHeight(m) == 462 &&
            CGDisplayModeGetPixelWidth(m) == 1920 && CGDisplayModeGetPixelHeight(m) == 462 &&
            hz >= 59.9 && hz <= 60.1) {
            CGError error = CGDisplaySetDisplayMode(ident, m, NULL);
            fprintf(stderr, "Selecting 1920x462@%.2f mode: CGError %d\n", hz, (int)error);
            attempted = YES;
            break;
        }
    }
    CFRelease(modes);
    return attempted;
}

static void print_geometry(CGDirectDisplayID ident) {
    CGRect b = CGDisplayBounds(ident);
    fprintf(stderr, "Virtual display %u: bounds=(%.0f,%.0f %.0fx%.0f), pixels=%zux%zu, main=%d\n",
            ident, b.origin.x, b.origin.y, b.size.width, b.size.height,
            CGDisplayPixelsWide(ident), CGDisplayPixelsHigh(ident), CGDisplayIsMain(ident));
    CFArrayRef modes = CGDisplayCopyAllDisplayModes(ident, NULL);
    if (!modes) { fprintf(stderr, "Display modes unavailable\n"); return; }
    CFIndex count = CFArrayGetCount(modes);
    fprintf(stderr, "Available modes: %ld\n", (long)count);
    for (CFIndex i = 0; i < count && i < 100; i++) {
        CGDisplayModeRef m = (CGDisplayModeRef)CFArrayGetValueAtIndex(modes, i);
        fprintf(stderr, "  %zux%zu pixels=%zux%zu refresh=%.2f\n",
                CGDisplayModeGetWidth(m), CGDisplayModeGetHeight(m),
                CGDisplayModeGetPixelWidth(m), CGDisplayModeGetPixelHeight(m),
                CGDisplayModeGetRefreshRate(m));
    }
    if (count > 100) fprintf(stderr, "  (remaining modes omitted)\n");
    CFRelease(modes);
}
int main(int argc, const char *argv[]) {
    @autoreleasepool {
        BOOL selfTest = argc == 2 && strcmp(argv[1], "--self-test") == 0;
        if (!(argc == 1 || selfTest || (argc == 2 && strcmp(argv[1], "--create") == 0))) {
            fprintf(stderr, "Usage: virtual-display [--create|--self-test]\n"); return 2;
        }
        Class descriptorClass = NSClassFromString(@"CGVirtualDisplayDescriptor");
        Class displayClass = NSClassFromString(@"CGVirtualDisplay");
        Class settingsClass = NSClassFromString(@"CGVirtualDisplaySettings");
        Class modeClass = NSClassFromString(@"CGVirtualDisplayMode");
        if (!descriptorClass || !displayClass || !settingsClass || !modeClass ||
            ![descriptorClass instancesRespondToSelector:@selector(setDispatchQueue:)] ||
            ![displayClass instancesRespondToSelector:@selector(initWithDescriptor:)] ||
            ![displayClass instancesRespondToSelector:@selector(applySettings:)] ||
            ![modeClass instancesRespondToSelector:@selector(initWithWidth:height:refreshRate:)]) {
            fprintf(stderr, "Private virtual display API unavailable on this macOS installation\n"); return 1;
        }
        if (selfTest) { puts("{\"available\":true}"); return 0; }
        struct sigaction action = {0};
        action.sa_handler = stop_handler;
        sigemptyset(&action.sa_mask);
        if (sigaction(SIGTERM, &action, NULL) || sigaction(SIGINT, &action, NULL)) {
            fprintf(stderr, "Unable to install signal handlers\n"); return 1;
        }
        @try {
            CGVirtualDisplayDescriptor *descriptor = [[descriptorClass alloc] init];
            if (!descriptor) { fprintf(stderr, "Unable to allocate display descriptor\n"); return 1; }
            [descriptor setDispatchQueue:dispatch_get_main_queue()];
            descriptor.name = @"JungleDesktop";
            descriptor.maxPixelsWide = 1920;
            descriptor.maxPixelsHigh = 462;
            descriptor.sizeInMillimeters = CGSizeMake(480, 116);
            descriptor.vendorID = 0x4A44;
            descriptor.productID = 0x4A44;
            descriptor.serialNum = 0x4A440001;
            __attribute__((objc_precise_lifetime)) CGVirtualDisplay *display = [[displayClass alloc] initWithDescriptor:descriptor];
            if (!display) { fprintf(stderr, "Unable to create virtual display\n"); return 1; }
            CGVirtualDisplayMode *mode = [[modeClass alloc] initWithWidth:1920 height:462 refreshRate:60.0];
            CGVirtualDisplaySettings *settings = [[settingsClass alloc] init];
            if (!mode || !settings) { fprintf(stderr, "Unable to allocate display mode or settings\n"); return 1; }
            settings.hiDPI = 0;
            settings.modes = @[mode];
            if (![display applySettings:settings]) { fprintf(stderr, "Unable to apply virtual display settings\n"); return 1; }
            CGDirectDisplayID ident = display.displayID;
            NSDate *deadline = [NSDate dateWithTimeIntervalSinceNow:10.0];
            BOOL modeAttempted = NO;
            while (!stopped && [deadline timeIntervalSinceNow] > 0) {
                if (ident && active(ident)) {
                    if (desired_geometry(ident)) break;
                    if (!modeAttempted) modeAttempted = select_desired_mode(ident);
                }
                [[NSRunLoop currentRunLoop] runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.1]];
            }
            if (stopped) return 0;
            if (!ident || !active(ident)) { fprintf(stderr, "Virtual display did not become active (id=%u)\n", ident); return 1; }
            CGRect bounds = CGDisplayBounds(ident);
            if (!desired_geometry(ident)) {
                fprintf(stderr, "Virtual display has unexpected dimensions after waiting 10 seconds\n");
                print_geometry(ident);
                return 1;
            }
            printf("{\"ready\":true,\"display_id\":%u,\"left\":%.0f,\"top\":%.0f,\"width\":%.0f,\"height\":%.0f}\n", ident, bounds.origin.x, bounds.origin.y, bounds.size.width, bounds.size.height);
            fflush(stdout);
            while (!stopped) [[NSRunLoop currentRunLoop] runUntilDate:[NSDate dateWithTimeIntervalSinceNow:0.2]];
            display = nil;
        } @catch (NSException *exception) {
            fprintf(stderr, "Virtual display API failed: %s\n", exception.reason.UTF8String ?: "unknown exception"); return 1;
        }
    }
    return 0;
}
