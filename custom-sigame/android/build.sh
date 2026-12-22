#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
export JAVA_HOME="${JAVA_HOME:-/Applications/Android Studio.app/Contents/jbr/Contents/Home}"
sdk="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
tools="$sdk/build-tools/${TOOLS_VERSION:-36.0.0}"
android="$sdk/platforms/${PLATFORM:-android-37.0}/android.jar"
export PATH="$JAVA_HOME/bin:$tools:$PATH"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp"/{classes,assets,dex}
cp game.html "$tmp/assets/"
jar="$tmp/http.jar"
curl -fsSL https://repo.maven.apache.org/maven2/org/nanohttpd/nanohttpd/2.3.1/nanohttpd-2.3.1.jar -o "$jar"
echo "de864c47818157141a24c9acb36df0c47d7bf15b7ff48c90610f3eb4e5df0e58  $jar" | shasum -a 256 -c -
javac -encoding UTF-8 --release 11 -cp "$android:$jar" -d "$tmp/classes" ./*.java
d8 --lib "$android" --min-api 28 --output "$tmp/dex" "$tmp"/classes/local/sigame/room/*.class "$jar"
aapt2 link -I "$android" --manifest AndroidManifest.xml -A "$tmp/assets" -o "$tmp/raw.apk"
(cd "$tmp/dex" && zip -q "$tmp/raw.apk" classes.dex)
zipalign -f 4 "$tmp/raw.apk" "$tmp/aligned.apk"
key="$HOME/.android/sigame-room-debug.jks"
mkdir -p "$HOME/.android"
if [ ! -f "$key" ]; then
  (umask 077; keytool -genkeypair -keystore "$key" -storepass android -keypass android -alias room -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Local Game Debug")
fi
apksigner sign --ks "$key" --ks-pass pass:android --out "$tmp/Room.apk" "$tmp/aligned.apk"
apksigner verify "$tmp/Room.apk"
cp "$tmp/Room.apk" "${1:-Room.apk}"
