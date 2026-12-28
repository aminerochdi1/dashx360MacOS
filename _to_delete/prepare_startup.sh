#!/bin/bash
# Turns a start-up video into the files the app plays. Needs ffmpeg.
# usage: tools/prepare_startup.sh <video file> [ffmpeg crop, for example 1224:688:28:16]
set -euo pipefail
out="$(dirname "$0")/../src/DashX360.App/Assets/Startup"
mkdir -p "$out"
ffmpeg -v error -y -i "$1" -an ${2:+-vf "crop=$2"} -r 30 -q:v 3 -f mjpeg "$out/startup.mjpg"
ffmpeg -v error -y -i "$1" -vn -ac 2 -ar 48000 -c:a pcm_s16le "$out/startup.wav"
