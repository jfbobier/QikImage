#!/usr/bin/env bash
set -euo pipefail
mkdir -p JPEG HEIC iv
g++ -O3 frames.cpp -o frames -lpng
for n in $(seq 0 16); do
    name=$(printf "frame%02d" "$n")
    ./frames "$n"
    cjpeg -quality 92 -outfile "JPEG/$name.jpg" frame.png
    heif-enc -q 85 -p preset=ultrafast -o "HEIC/$name.heic" frame.png
    echo "$name"
done

mkdir -p startup/{small-jpeg,large-jpeg,large-heic}
cp JPEG/frame00.jpg startup/large-jpeg/photo.jpg
cp HEIC/frame00.heic startup/large-heic/photo.heic
# Downsample the exact same source used to encode both of the large images.
./frames 0
ffmpeg -loglevel error -y -i frame.png -vf scale=512:384:flags=lanczos -frames:v 1 -pix_fmt rgb24 startup/control.png
cjpeg -quality 92 -outfile startup/small-jpeg/photo.jpg startup/control.png
wc -c startup/*/photo.*
