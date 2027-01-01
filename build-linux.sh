set -e
rm -rf AppDir squashfs-root
mkdir -p AppDir/usr/bin

dotnet publish SignDesigner.csproj -c Release -r linux-x64 --self-contained true -p:InvariantGlobalization=true -o AppDir/usr/bin
cp -RT scad AppDir/usr/bin/scad

chmod +x OpenSCAD-*.AppImage appimagetool-x86_64.AppImage
./OpenSCAD-*.AppImage --appimage-extract > /dev/null
mv squashfs-root AppDir/usr/bin/openscad

cat > AppDir/AppRun <<'EOF'
#!/bin/sh
exec "$(dirname "$(readlink -f "$0")")/usr/bin/SignDesigner" "$@"
EOF
chmod +x AppDir/AppRun

cat > AppDir/braillesignmaker.desktop <<EOF
[Desktop Entry]
Type=Application
Name=Braille Sign Maker
Exec=SignDesigner
Icon=braillesignmaker
Categories=Utility;
EOF

cat > AppDir/braillesignmaker.svg <<EOF
<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256">
  <rect width="256" height="256" rx="32" fill="#1f4e79"/>
  <g fill="#fff"><circle cx="90" cy="70" r="22"/><circle cx="90" cy="128" r="22"/><circle cx="166" cy="128" r="22"/><circle cx="90" cy="186" r="22"/></g>
</svg>
EOF

chmod -R a+rX AppDir
ARCH=x86_64 ./appimagetool-x86_64.AppImage --appimage-extract-and-run AppDir BrailleSignMaker-x86_64.AppImage
echo "Finished"
