# sherpa-onnx (vendored)

Runs the speech model behind voice typing (`Assets/Scripts/SS3D/Systems/Comms/Voice/`) and the station AI's voice
(`Assets/Scripts/SS3D/Systems/Comms/StationVoice/`), on the player's own computer.
sherpa-onnx 2.0.4 is Apache-2.0 (`LICENSE.txt`); its ONNX Runtime 1.28.2 is MIT. The notices that ship with the game are
in `Assets/StreamingAssets/Licenses/VoiceTyping/`, and those of the station voice in `StationVoice/` beside it.

All files are unmodified upstream builds, with text to speech. Never go back to a version before 2.0 with it: until then
text to speech brought GPL code (espeak-ng), which
[2.0.0 removed](https://github.com/k2-fsa/sherpa-onnx/blob/v2.0.4/CHANGELOG.md).

| Source | SHA-256 of the download |
|---|---|
| [NuGet `org.k2fsa.sherpa.onnx` 2.0.4](https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/2.0.4/org.k2fsa.sherpa.onnx.2.0.4.nupkg) | `899d99b2d6dac47490771872c9317238077fd2a931b2df705d82620ee820687d` |
| [`sherpa-onnx-v2.0.4-linux-x64-shared-lib.tar.bz2`](https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-linux-x64-shared-lib.tar.bz2) | `aa6c181dc00285bb56ad0c9d7dcce77e536d44e265f96cb87da29cc8761ab242` |
| [`sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-lib.tar.bz2`](https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-lib.tar.bz2) | `895a0160132486804490370626028fc97eac9c2fa3fcf6284b838ebbe4d15050` |

| File | Platforms | SHA-256 |
|---|---|---|
| `sherpa-onnx.dll` (C# wrapper, from NuGet `lib/netstandard2.0`) | all | `f90a3935a47f629e9a737f3eac12788bae1ddbfbee617951b08a1828f85fd599` |
| `x86_64/libsherpa-onnx-c-api.so` | Linux client and editor | `601cc50a4d8c53db858e150dd2377b64a2be9016ce805b8acbfc54e1d47134e7` |
| `x86_64/libonnxruntime.so` | Linux client and editor | `4b3607aebd1784b26b6f9b20e4bd974c7ab8287043e4d095cb7d2cb40b5e566e` |
| `x86_64/sherpa-onnx-c-api.dll` | Windows client and editor | `31e8f5556639c8688dee865499f7684f40751bf4b7ffbc506bfdd5d1181991e4` |
| `x86_64/onnxruntime.dll` | Windows client and editor | `7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25` |

The dedicated server leaves the native files out (`!UNITY_SERVER`).

To update: take the same five files from a newer release (wrapper and native files from the same version), keep the
`.meta` files, update this page and `NOTICES.txt`, and check that a line transcribes and one is spoken on Linux and Windows.
