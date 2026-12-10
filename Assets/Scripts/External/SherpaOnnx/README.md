# sherpa-onnx (vendored)

Runs the speech model behind voice typing (`Assets/Scripts/SS3D/Systems/Comms/Voice/`), on the player's own computer.
sherpa-onnx 2.0.4 is Apache-2.0 (`LICENSE.txt`); its ONNX Runtime 1.28.2 is MIT. The notices that ship with the game are
in `Assets/StreamingAssets/Licenses/VoiceTyping/`.

All files are unmodified upstream builds. The native ones are the **no-tts** build: the NuGet runtime packages have text to
speech in them, which brings GPL code (espeak-ng).

| Source | SHA-256 of the download |
|---|---|
| [NuGet `org.k2fsa.sherpa.onnx` 2.0.4](https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/2.0.4/org.k2fsa.sherpa.onnx.2.0.4.nupkg) | `899d99b2d6dac47490771872c9317238077fd2a931b2df705d82620ee820687d` |
| [`sherpa-onnx-v2.0.4-linux-x64-shared-no-tts-lib.tar.bz2`](https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-linux-x64-shared-no-tts-lib.tar.bz2) | `dcf27991f0c4becbc631087df6bb7459ebd9a87cbf7d92d5fbd4c77a7ba61293` |
| [`sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-no-tts-lib.tar.bz2`](https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-no-tts-lib.tar.bz2) | `cb82aa455d4058ab68b64ba0db79f35aabc407c93b679608116555ea1b6a18ae` |

| File | Platforms | SHA-256 |
|---|---|---|
| `sherpa-onnx.dll` (C# wrapper, from NuGet `lib/netstandard2.0`) | all | `f90a3935a47f629e9a737f3eac12788bae1ddbfbee617951b08a1828f85fd599` |
| `x86_64/libsherpa-onnx-c-api.so` | Linux client and editor | `a01f09f095921f3c920d4ab9034d91a8517970741eac6e818fbb8385ce921a3f` |
| `x86_64/libonnxruntime.so` | Linux client and editor | `4b3607aebd1784b26b6f9b20e4bd974c7ab8287043e4d095cb7d2cb40b5e566e` |
| `x86_64/sherpa-onnx-c-api.dll` | Windows client and editor | `7040c4df0b2ef8aceed05e63e5ed97fc23377122b84a6b86798695f879dac57e` |
| `x86_64/onnxruntime.dll` | Windows client and editor | `7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25` |

The dedicated server leaves the native files out (`!UNITY_SERVER`).

To update: take the same five files from a newer release (wrapper and native files from the same version), keep the
`.meta` files, update this page and `NOTICES.txt`, and check that a line transcribes on Linux and Windows.
