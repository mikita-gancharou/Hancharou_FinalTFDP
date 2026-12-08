#!/usr/bin/env bash
# Run the Linux playtest build on the discrete NVIDIA GPU (PRIME render offload).
# Without this a hybrid laptop (prime-select "on-demand") renders on the integrated GPU.
#     Tools/Playtest/play.sh                      # fullscreen
#     Tools/Playtest/play.sh -screen-fullscreen 0 -screen-width 1600 -screen-height 900
set -e
cd "$(dirname "$0")/../../Builds/Playtest"
export __NV_PRIME_RENDER_OFFLOAD=1 __GLX_VENDOR_LIBRARY_NAME=nvidia __VK_LAYER_NV_optimus=NVIDIA_only
exec ./TFDPRacing.x86_64 "$@"
