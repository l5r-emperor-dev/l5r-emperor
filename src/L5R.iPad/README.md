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
  cmake --build "artifacts/$sdk" --config Debug --target Emperor -- CODE_SIGNING_ALLOWED=NO
done
```

The portable table and version tests also build without Apple frameworks
on non-Apple C++23 hosts. The macOS preview requests 60 Hz. Measure actual
performance on a device before choosing a shipping rate.

## Sealed hello experiment

This host test needs OpenSSL 3, POSIX pipes and the pinned .NET SDK.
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
creates two temporary rooms on that referee. Use only with isolated storage
and dispose of that test instance afterward.

The harness fetches the public health report, reserves a seat only after
the C++ version check, and carries TLS bytes over the outer WebSocket.
The C++ probe generates an ephemeral device key and checks the referee's
SubjectPublicKeyInfo against the expected SHA-256 identifier during mutual
TLS. Only loopback tests use the health claim as the expected key. Hosted
play must use the trusted referee list. A second attempt deliberately
expects a different key and must stop at authentication.

The probe encodes one fixed v7 hello with empty name and catalogue, checks
it byte for byte against Core in a separate fixture, sends a masked inner
WebSocket frame and checks the first reply's framing and message type.
It does not decode a complete game view or persist a seat. The renderer
is offline and has no dependency on the test harness or OpenSSL.
