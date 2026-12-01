#!/usr/bin/env bash
# One-click development environment setup for tML-Pocket-Launcher (Linux/macOS).
#
# The Gradle and CMake builds invoke PowerShell scripts, so PowerShell 7 (pwsh)
# is required on non-Windows hosts. Everything else mirrors the Windows script:
# tool checks, Android SDK packages, submodules, UI dependencies, tModLoader
# compile-only references and a managed sanity build.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROBLEMS=()
TML_ROOT="${TML_ROOT:-${TML_REFERENCE_ROOT:-}}"
ANDROID_SDK="${ANDROID_SDK:-}"
DO_BUILD=0
DO_INSTALL=0
ASSUME_YES=0

usage() {
    cat <<'EOF'
Usage: scripts/setup-environment.sh [options]

  --tml-root PATH     Precompiled tModLoader release (folder with tMLMod.targets)
  --android-sdk PATH  Android SDK location (default: auto-detect)
  --install           Attempt to install missing tools automatically
  --build             Also build the debug APK at the end
  -y, --yes           Do not ask for confirmation with --install
  -h, --help          Show this help

Environment: TML_ROOT / TML_REFERENCE_ROOT and ANDROID_SDK are also honoured.
EOF
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --tml-root)     TML_ROOT="${2:-}"; shift 2 ;;
        --android-sdk)  ANDROID_SDK="${2:-}"; shift 2 ;;
        --install)      DO_INSTALL=1; shift ;;
        --build)        DO_BUILD=1; shift ;;
        -y|--yes)       ASSUME_YES=1; shift ;;
        -h|--help)      usage; exit 0 ;;
        *) echo "Unknown option: $1" >&2; usage; exit 2 ;;
    esac
done

if [[ -t 1 ]]; then
    C_STEP=$'\033[36m'; C_OK=$'\033[32m'; C_WARN=$'\033[33m'; C_ERR=$'\033[31m'; C_DIM=$'\033[90m'; C_END=$'\033[0m'
else
    C_STEP=''; C_OK=''; C_WARN=''; C_ERR=''; C_DIM=''; C_END=''
fi

step() { printf '\n%s=== %s ===%s\n' "$C_STEP" "$1" "$C_END"; }
ok()   { printf '  %s[OK]%s %s\n' "$C_OK" "$C_END" "$1"; }
warn() { printf '  %s[!!]%s %s\n' "$C_WARN" "$C_END" "$1"; PROBLEMS+=("$1"); }
fail() { printf '  %s[XX]%s %s\n' "$C_ERR" "$C_END" "$1"; PROBLEMS+=("$1"); }
info() { printf '  %s%s%s\n' "$C_DIM" "$1" "$C_END"; }

confirm() {
    [[ $ASSUME_YES -eq 1 ]] && return 0
    [[ ! -t 0 ]] && return 1
    read -r -p "  $1 [y/N] " reply
    [[ "$reply" =~ ^[Yy]$ ]]
}

have() { command -v "$1" >/dev/null 2>&1; }

OS="$(uname -s)"
IS_MAC=0
[[ "$OS" == "Darwin" ]] && IS_MAC=1

PKG=""
if [[ $IS_MAC -eq 1 ]]; then PKG="brew"
elif have apt-get; then PKG="apt"
elif have dnf; then PKG="dnf"
elif have pacman; then PKG="pacman"
elif have zypper; then PKG="zypper"
fi

read_dotnet_major() { have dotnet && dotnet --version 2>/dev/null | cut -d. -f1; }

# ------------------------------------------------------------------ 1. tools
step "1/7  Core tools (Git, .NET 10, JDK 21, Node 22+, PowerShell 7)"

if have git; then ok "git $(git --version | awk '{print $3}')"; else fail "git is required"; fi

DOTNET_MAJOR="$(read_dotnet_major || true)"
if [[ "${DOTNET_MAJOR:-0}" == "10" ]]; then
    ok ".NET SDK $(dotnet --version)"
else
    if [[ $DO_INSTALL -eq 1 ]] && confirm ".NET SDK 10 is missing. Install it into ~/.dotnet?"; then
        info "Running dotnet-install.sh (channel 10.0)..."
        curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
        bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
        export PATH="$HOME/.dotnet:$PATH"
        export DOTNET_ROOT="$HOME/.dotnet"
        DOTNET_MAJOR="$(read_dotnet_major || true)"
    fi
    if [[ "${DOTNET_MAJOR:-0}" == "10" ]]; then ok ".NET SDK $(dotnet --version)"
    else fail ".NET SDK 10 missing. Install: https://dot.net/v1/dotnet-install.sh --channel 10.0"; fi
fi

if have node && [[ "$(node -v | sed 's/^v\([0-9]*\).*/\1/')" -ge 22 ]]; then
    ok "Node.js $(node -v)"
else
    if [[ $DO_INSTALL -eq 1 ]] && confirm "Node.js 22+ is missing. Install it now?"; then
        case "$PKG" in
            apt)  curl -fsSL https://deb.nodesource.com/setup_22.x | sudo -E bash - && sudo apt-get install -y nodejs ;;
            dnf)  sudo dnf install -y "https://rpm.nodesource.com/pub_22.x/nodistro/repo/nodesource-release-nodistro-1.noarch.rpm" || true; sudo dnf install -y nodejs ;;
            brew) brew install node ;;
            *)    warn "Install Node.js 22+ manually: https://nodejs.org" ;;
        esac
    fi
    if have node && [[ "$(node -v | sed 's/^v\([0-9]*\).*/\1/')" -ge 22 ]]; then ok "Node.js $(node -v)"
    else fail "Node.js 22+ missing (the launcher UI build needs it)."; fi
fi

find_jdk() {
    local candidates=()
    [[ -n "${JAVA_HOME:-}" ]] && candidates+=("$JAVA_HOME")
    candidates+=(/usr/lib/jvm/*21* /usr/lib/jvm/*-21-* /usr/lib/jvm/temurin-21* /opt/android-studio/jbr "$HOME/.jdks"/*21*)
    if [[ $IS_MAC -eq 1 ]]; then
        candidates+=("/Applications/Android Studio.app/Contents/jbr/Contents/Home")
        candidates+=("$(/usr/libexec/java_home -v 21 2>/dev/null || true)")
    fi
    local cand version
    for cand in ${candidates[@]+"${candidates[@]}"}; do
        [[ -z "$cand" || ! -x "$cand/bin/java" ]] && continue
        version="$("$cand/bin/java" -version 2>&1 | head -n1)"
        if [[ "$version" =~ \"21\. ]]; then
            (cd "$cand" && pwd -P)
            return 0
        fi
    done
    return 1
}

JDK="$(find_jdk || true)"
if [[ -z "$JDK" ]]; then
    if [[ $DO_INSTALL -eq 1 ]] && confirm "JDK 21 is missing. Install it with $PKG?"; then
        case "$PKG" in
            apt)    sudo apt-get update && sudo apt-get install -y openjdk-21-jdk ;;
            dnf)    sudo dnf install -y java-21-openjdk-devel ;;
            pacman) sudo pacman -S --noconfirm jdk21-openjdk ;;
            zypper) sudo zypper install -y java-21-openjdk-devel ;;
            brew)   brew install openjdk@21 ;;
            *)      warn "Install a JDK 21 manually." ;;
        esac
        JDK="$(find_jdk || true)"
    fi
fi
if [[ -n "$JDK" ]]; then
    ok "JDK 21: $JDK"
    # sdkmanager and Gradle both need this before anything else runs.
    export JAVA_HOME="$JDK"
else
    fail "JDK 21 missing (install openjdk-21-jdk or set JAVA_HOME)."
fi

if have pwsh; then
    ok "PowerShell $(pwsh -NoProfile -Command '$PSVersionTable.PSVersion.ToString()' 2>/dev/null || echo 7)"
else
    # Gradle and CMake execute the repository's .ps1 scripts on every build.
    # Prefer a system package: GUI-launched Android Studio inherits the system
    # PATH, but not ~/.dotnet/tools, and the dotnet tool build of PowerShell
    # needs its matching .NET runtime installed.
    if [[ $DO_INSTALL -eq 1 ]] && confirm "PowerShell 7 (pwsh) is required by the build. Install it?"; then
        case "$PKG" in
            apt)
                if ! sudo apt-get install -y powershell 2>/dev/null; then
                    info "Adding the Microsoft package feed..."
                    . /etc/os-release
                    curl -fsSL "https://packages.microsoft.com/config/ubuntu/${VERSION_ID:-24.04}/packages-microsoft-prod.deb" -o /tmp/ms-prod.deb \
                        && sudo dpkg -i /tmp/ms-prod.deb \
                        && sudo apt-get update \
                        && sudo apt-get install -y powershell \
                        || warn "Could not add the Microsoft feed (non-Ubuntu?). See https://learn.microsoft.com/powershell/scripting/install/installing-powershell"
                fi ;;
            dnf)    sudo dnf install -y powershell || warn "Add the Microsoft package feed, then install 'powershell'." ;;
            pacman) sudo pacman -S --noconfirm powershell-bin || warn "Install powershell-bin from the AUR." ;;
            brew)   brew install --cask powershell ;;
            *)      warn "Install PowerShell 7: https://learn.microsoft.com/powershell/scripting/install/installing-powershell" ;;
        esac
        if ! have pwsh && have dotnet; then
            info "Falling back to the dotnet global tool (needs a matching .NET runtime)..."
            dotnet tool install --global PowerShell >/dev/null 2>&1 || true
            export PATH="$HOME/.dotnet/tools:$PATH"
        fi
    fi
    if have pwsh; then ok "PowerShell $(pwsh -NoProfile -Command '$PSVersionTable.PSVersion.ToString()' 2>/dev/null)"
    else fail "PowerShell 7 (pwsh) missing. The Gradle/CMake build runs the repository's .ps1 scripts."; fi
fi

# ------------------------------------------------------------- 2. Android SDK
step "2/7  Android SDK (platform 37, NDK 30.0.14904198 rc1, CMake 3.22.1)"

LOCAL_PROPS="$REPO_ROOT/android/local.properties"
# Priority: explicit flag/env > local.properties > ANDROID_HOME > common paths.
SDK="$ANDROID_SDK"
if [[ -z "$SDK" && -f "$LOCAL_PROPS" ]]; then
    SDK="$(sed -n 's/^sdk\.dir=//p' "$LOCAL_PROPS" | head -n1 | sed 's/\\\\/\//g; s/\\:/:/g')"
fi
[[ -z "$SDK" ]] && SDK="${ANDROID_HOME:-}"
[[ -z "$SDK" ]] && SDK="${ANDROID_SDK_ROOT:-}"
# A leftover Windows path in local.properties must not win over a real install.
[[ -n "$SDK" && ! -d "$SDK" ]] && SDK=""
if [[ -z "$SDK" ]]; then
    for cand in "$HOME/Android/Sdk" "$HOME/android-sdk" /usr/lib/android-sdk /opt/android-sdk; do
        [[ -d "$cand" ]] && { SDK="$cand"; break; }
    done
fi

if [[ -z "$SDK" || ! -d "$SDK" ]]; then
    if [[ $DO_INSTALL -eq 1 ]] && confirm "No Android SDK found. Download command-line tools to ~/Android/Sdk?"; then
        for tool in curl unzip; do
            have "$tool" || { fail "$tool is required to download the SDK. Install it first."; break; }
        done
        if have curl && have unzip; then
            SDK="$HOME/Android/Sdk"
            mkdir -p "$SDK/cmdline-tools"
            info 'Fetching Android command-line tools...'
            curl -fsSL -o /tmp/android-cmdline-tools.zip https://dl.google.com/android/repository/commandlinetools-linux-13114758_latest.zip
            rm -rf "$SDK/cmdline-tools/latest" /tmp/android-cmdline-tools-unpack
            mkdir -p /tmp/android-cmdline-tools-unpack
            unzip -q /tmp/android-cmdline-tools.zip -d /tmp/android-cmdline-tools-unpack
            mv /tmp/android-cmdline-tools-unpack/cmdline-tools "$SDK/cmdline-tools/latest"
        fi
    fi
fi

if [[ -n "$SDK" && -d "$SDK" ]]; then
    SDK="$(cd "$SDK" && pwd -P)"
    ok "SDK: $SDK"
    printf 'sdk.dir=%s\n' "$SDK" > "$LOCAL_PROPS"
    ok "android/local.properties written"

    SDKMANAGER="$(find "$SDK/cmdline-tools" -maxdepth 3 -name sdkmanager -type f 2>/dev/null | sort | tail -n1 || true)"
    if [[ -z "$SDKMANAGER" ]]; then
        fail "sdkmanager not found under cmdline-tools. Install 'Android SDK Command-line Tools'."
    else
        yes | "$SDKMANAGER" --sdk_root="$SDK" --licenses >/dev/null 2>&1 || true

        ensure_pkg() { # <package> <marker path> [extra sdkmanager args...]
            local pkg="$1" marker="$2"; shift 2
            if [[ -e "$SDK/$marker" ]]; then ok "$pkg"; return 0; fi
            info "Installing $pkg ..."
            yes | "$SDKMANAGER" --sdk_root="$SDK" "$pkg" "$@" >/dev/null 2>&1 || true
            if [[ -e "$SDK/$marker" ]]; then ok "$pkg"; else fail "Failed to install $pkg"; fi
        }

        ensure_pkg platform-tools platform-tools
        if [[ -d "$SDK/platforms/android-37" || -d "$SDK/platforms/android-37.0" ]]; then
            ok 'platforms;android-37'
        else
            ensure_pkg 'platforms;android-37.0' platforms/android-37.0 || true
            [[ -d "$SDK/platforms/android-37" || -d "$SDK/platforms/android-37.0" ]] || ensure_pkg 'platforms;android-37' platforms/android-37
        fi
        ensure_pkg 'cmake;3.22.1' cmake/3.22.1
        if [[ -d "$SDK/ndk/30.0.14904198" ]]; then
            ok 'ndk;30.0.14904198'
        else
            ensure_pkg 'ndk;30.0.14904198' ndk/30.0.14904198 --channel=3
            [[ -d "$SDK/ndk/30.0.14904198" ]] || ensure_pkg 'ndk;30.0.14904198' ndk/30.0.14904198
        fi
    fi
else
    fail "Android SDK not found. Install Android Studio once, or pass --android-sdk <path>. "
fi

# Persist the Gradle JVM in the user-level settings so the tracked repository
# file stays machine-neutral.
if [[ -n "$JDK" ]]; then
    mkdir -p "$HOME/.gradle"
    USER_GRADLE_PROPS="$HOME/.gradle/gradle.properties"
    if [[ -f "$USER_GRADLE_PROPS" ]]; then
        grep -v '^org\.gradle\.java\.home=' "$USER_GRADLE_PROPS" > "$USER_GRADLE_PROPS.tmp" || true
        mv "$USER_GRADLE_PROPS.tmp" "$USER_GRADLE_PROPS"
    fi
    printf 'org.gradle.java.home=%s\n' "$JDK" >> "$USER_GRADLE_PROPS"
    ok "org.gradle.java.home -> $JDK"
    export JAVA_HOME="$JDK"
fi

# If a previous Windows run left a pinned path in the tracked file, drop it.
GRADLE_PROPS="$REPO_ROOT/android/gradle.properties"
if grep -q '^org\.gradle\.java\.home=' "$GRADLE_PROPS" 2>/dev/null; then
    grep -v '^org\.gradle\.java\.home=' "$GRADLE_PROPS" > "$GRADLE_PROPS.tmp"
    mv "$GRADLE_PROPS.tmp" "$GRADLE_PROPS"
    ok 'android/gradle.properties: removed machine-specific org.gradle.java.home'
fi

# --------------------------------------------------------------- 3. submodules
step "3/7  Native submodules (external/)"
if (cd "$REPO_ROOT" && git submodule update --init --recursive \
        external/SDL external/FNA3D external/FAudio external/tML-Pocket-Patches); then
    ok 'external/SDL, FNA3D, FAudio, tML-Pocket-Patches ready'
else
    fail 'git submodule update failed'
fi

# -------------------------------------------------------------- 4. launcher UI
step "4/7  Launcher UI dependencies (ui/launcher)"
if have node; then
    if [[ ! -f "$REPO_ROOT/ui/launcher/node_modules/vite/bin/vite.js" ]]; then
        if (cd "$REPO_ROOT/ui/launcher" && npm ci); then ok 'ui/launcher node_modules ready'
        else fail 'npm ci failed'; fi
    else
        ok 'ui/launcher node_modules ready'
    fi
else
    warn 'Skipped UI dependencies (Node.js missing).'
fi

# ------------------------------------------------------- 5. game references
step "5/7  tModLoader compile-only references"
REF_CONFIG="$REPO_ROOT/build/game-references/source.txt"
[[ -z "$TML_ROOT" && -f "$REF_CONFIG" ]] && TML_ROOT="$(cat "$REF_CONFIG")"

if [[ -z "$TML_ROOT" || ! -f "$TML_ROOT/tMLMod.targets" ]]; then
    info 'A precompiled tModLoader release is required (folder with tMLMod.targets + tModLoader.dll).'
    if [[ -t 0 ]]; then
        read -r -p '  Enter the tModLoader release path (empty to skip): ' answer || true
        [[ -n "${answer:-}" ]] && TML_ROOT="${answer%\"}" && TML_ROOT="${TML_ROOT#\"}"
    fi
fi

if [[ -n "$TML_ROOT" && -f "$TML_ROOT/tMLMod.targets" ]]; then
    if have pwsh; then
        pwsh -NoProfile -NonInteractive -File "$REPO_ROOT/scripts/build/prepare-game-references.ps1" -TmlRoot "$TML_ROOT" \
            && ok "References staged from $TML_ROOT" \
            || fail 'prepare-game-references failed'
    else
        fail 'PowerShell 7 missing; cannot stage game references.'
    fi
else
    warn 'Game references not prepared. Rerun with --tml-root <precompiled tML release>.'
fi

# ------------------------------------------------------------ 6. managed build
step "6/7  Managed solution sanity build"
if [[ "$(read_dotnet_major || echo 0)" == "10" && -f "$REPO_ROOT/build/game-references/tModLoader.dll" ]]; then
    if (cd "$REPO_ROOT" && dotnet build MobileLauncher.slnx -c Release --nologo -v quiet -tl:false); then
        ok 'MobileLauncher.slnx builds'
    else
        fail 'dotnet build failed'
    fi
else
    warn 'Skipped managed build (.NET or game references missing).'
fi

# --------------------------------------------------------------- 7. debug APK
step "7/7  Android debug APK"
chmod +x "$REPO_ROOT/android/gradlew" 2>/dev/null || true
if [[ $DO_BUILD -eq 1 ]]; then
    if (cd "$REPO_ROOT/android" && ./gradlew :app:assembleDebug --console=plain); then
        ok 'APK: android/app/build/outputs/apk/debug/app-arm64-v8a-debug.apk'
    else
        fail 'Gradle build failed'
    fi
else
    info 'Skipped (pass --build to also produce the debug APK).'
fi

# ------------------------------------------------------------------- summary
echo
if [[ ${#PROBLEMS[@]} -eq 0 ]]; then
    printf '%sEnvironment ready. Build with:%s\n' "$C_OK" "$C_END"
    printf '%s  cd android && ./gradlew :app:assembleDebug --console=plain%s\n' "$C_OK" "$C_END"
else
    printf '%sSetup finished with issues:%s\n' "$C_WARN" "$C_END"
    for problem in ${PROBLEMS[@]+"${PROBLEMS[@]}"}; do printf '  - %s\n' "$problem"; done
    exit 1
fi
