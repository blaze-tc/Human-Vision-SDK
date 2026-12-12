#!/usr/bin/env bash
# 在独立目录编译 7.1 的 Android RTSP 运行库。Windows 使用 Git Bash、MSYS make 和 VS x64 环境。
# NDK r28b 的 LLVM bin 目录应在 PATH 前部。将生成目录传给两处 CMake 的 HV_FFMPEG_LIB_DIR。
set -euo pipefail
export LC_ALL=C
archive=${1:?Pass ffmpeg-7.1.tar.xz from prepare_live_dependencies.py}
work=${2:?Pass a new working directory without spaces}
[[ "$work" != *' '* && ! -e "$work" ]] || { echo "Expected a new path without spaces" >&2; exit 1; }
echo "40973d44970dbc83ef302b0609f2e74982be2d85916dd2ee7472d30678a7abe6  $archive" | sha256sum -c -
mkdir -p "$work"
tar -xf "$archive" -C "$work"
cd "$work"
prefix=$PWD/android
mkdir "$prefix"
cd ffmpeg-7.1
host=${HOST_CC:-cc}
case "$(uname -s)" in
  MINGW*|MSYS*) host=${HOST_CC:-clang --target=x86_64-pc-windows-msvc} ;;
esac
sh configure --host-cc="$host" --prefix="$prefix" --target-os=android --arch=aarch64 --cpu=armv8-a \
    --enable-cross-compile --cc="clang --target=aarch64-linux-android26" \
    --cxx="clang++ --target=aarch64-linux-android26" --ar=llvm-ar --ranlib=llvm-ranlib \
    --strip=llvm-strip --nm=llvm-nm --enable-shared --disable-static --disable-programs \
    --disable-doc --disable-autodetect --disable-gpl --disable-nonfree --disable-debug \
    --disable-symver --disable-avdevice --disable-avfilter --disable-postproc --disable-encoders \
    --disable-muxers --disable-indevs --disable-outdevs --disable-filters --disable-hwaccels \
    --enable-network --enable-pic --extra-ldflags="-Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384" \
    --disable-decoders --enable-decoder=h264,hevc,mjpeg,mpeg4,mpeg2video,h263,vp8,vp9,av1,rawvideo,aac,pcm_alaw,pcm_mulaw,opus,vorbis,mp3 \
    --disable-demuxers --enable-demuxer=rtsp,sdp,rtp,mpegts,mov,flv,matroska,h264,hevc,avi,mjpeg \
    --disable-protocols --enable-protocol=file,pipe,rtp,udp,tcp,http,httpproxy,data,rtmp
make -j"${JOBS:-4}"
for lib in avcodec avformat avutil swresample swscale; do
    cp -L "lib$lib/lib$lib.so" "$prefix/"
done
printf 'HV_FFMPEG_LIB_DIR=%s\n' "$prefix"
