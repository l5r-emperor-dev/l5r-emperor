# Emperor table prototype

Run from the checkout root on a Mac with Xcode selected and CMake 3.24 or newer.
The app uses Metal's runtime compiler. The optional offline toolchain and the
catalogue download are unnecessary for this sample.

```sh
cmake -S src/L5R.iPad -B artifacts/ipad
cmake --build artifacts/ipad
ctest --test-dir artifacts/ipad --output-on-failure
open artifacts/ipad/Emperor.app
```

Tap or click to select. Tap the same card again to bow or straighten it.
Drag to lift and tilt. Release to return, or use Escape on Mac. There are
no legal drop targets in this visual experiment. Hold for about half a
second to inspect. Hold Yasutora or the exposed weapon to spread both.
Tap anywhere to close. Tap empty cloth to send fire from the selection
or Yasutora. The system Reduce Motion setting skips travel and fire.

The table uses ten existing Lion/Crane JPEGs at their printed aspect ratio,
both original backs, the upper part of the approved B3 fortress hall and
the phase 8 navy mat. CMake copies these into local app bundles. Keep
bundles and captures private. To capture the shared Metal pass on Mac
without capturing the desktop, run the following with an existing directory.

```sh
artifacts/ipad/Emperor.app/Contents/MacOS/Emperor --capture artifacts/ipad
```

## iPad

Generate separate projects for iPadOS hardware and Simulator. These commands
compile unsigned builds. To run, open the corresponding Emperor.xcodeproj,
select the Emperor scheme and an installed landscape iPad simulator or a
registered iPad. For a device choose your development team and a unique
bundle identifier in Signing & Capabilities and enable Developer Mode.

```sh
for sdk in iphoneos iphonesimulator; do
  cmake -G Xcode -S src/L5R.iPad -B "artifacts/$sdk" -DCMAKE_SYSTEM_NAME=iOS \
    -DCMAKE_OSX_SYSROOT="$sdk" -DCMAKE_OSX_DEPLOYMENT_TARGET=17.0
  cmake --build "artifacts/$sdk" --config Debug --target Emperor Session -- CODE_SIGNING_ALLOWED=NO
done
```

The portable table and version tests also build without Apple frameworks
on non-Apple C++23 hosts. The macOS preview requests 60 Hz. Measure actual
performance on a device before choosing a shipping rate.

## Two-seat deal and reconnect experiment

This Mac host test needs OpenSSL 3 and the pinned .NET SDK.
On Apple Silicon with Homebrew OpenSSL, use a separate build directory.

```sh
cmake -S src/L5R.iPad -B artifacts/probe -DSEALED_PROBE=ON \
  -DOPENSSL_ROOT_DIR=/opt/homebrew/opt/openssl@3
cmake --build artifacts/probe --target SealedProbe
bash -c 'source tools/env.sh && dotnet run --project src/L5R.iPad/interop -- artifacts/probe/SealedProbe'
```

By default the C# test starts an isolated referee on a random loopback port.
An optional second argument after the probe path is a local port forwarded
over trusted SSH to a disposable test referee bound to loopback. This mode
creates one temporary room on that referee. Use isolated storage and
dispose of the instance afterward.

The C# harness supplies synthetic fixtures and starts the server. To run
the native test alone with a disposable server already on localhost port
5210, use `artifacts/probe/SealedProbe 5210`. The port is the only argument.
The Apple adapter uses ephemeral URL sessions for the binary health check,
reservations and outer WebSockets. It accepts only numeric loopback and
refuses redirects. The C++ probe generates two ephemeral device identities,
pins the referee public key in mutual TLS, and sends masked binary frames
inside the encrypted stream. Only loopback tests use the health claim as
the expected key. Hosted play will need the trusted referee list.

The test checks the following behaviour.

- Compare the v7 hello, commit, reveal and first reveal after reconnect
  byte for byte against Core. Reject truncated, corrupt and wrong-room deals.
- Reserve a starter room and join it with a second device key. Both seats
  must see the same referee and player commitments before either reveals.
- Close the creator connection. Reconnect with the same in-memory seat and
  require the original commitments before sending a reveal on the fresh
  connection. Verify both players' values against their commitments.
- Expect a different key in a final connection and require authentication
  to stop it.

This experiment handles the initial starter deal only. Room presence is
ignored. It does not consume game views, verify card openings, or persist
seats across process restarts. The Apple transport and portable codec build
for iPad. The OpenSSL test driver runs on Mac. The renderer remains offline.
