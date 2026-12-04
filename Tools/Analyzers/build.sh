#!/usr/bin/env bash
# Builds the SS3D analyzer and copies it into the embedded package Packages/com.ss3d.analyzers/, where Unity runs it on every assembly (a package folder with no asmdef; everything under Assets/ sits below the Assembly-CSharp-Assets asmdef).
# The build is deterministic: CI rebuilds it and fails if the committed DLL differs. Needs the .NET SDK global.json pins.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
# From here, so global.json pins the SDK (CI uses it; a different SDK builds different bytes).
cd "$here"
dotnet build "$here/SS3D.Analyzers/SS3D.Analyzers.csproj" -c Release --nologo -v quiet -nodeReuse:false -p:UseSharedCompilation=false
mkdir -p "$repo/Packages/com.ss3d.analyzers"
cp "$here/SS3D.Analyzers/bin/Release/netstandard2.0/SS3D.Analyzers.dll" "$repo/Packages/com.ss3d.analyzers/SS3D.Analyzers.dll"
echo "Copied to Packages/com.ss3d.analyzers/SS3D.Analyzers.dll"
