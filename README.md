# KillClipper

Clippt deine Fortnite-Kills automatisch. KillClipper nimmt im Hintergrund die letzten Sekunden auf (Replay-Buffer). Sobald der Eliminierungs-Banner auf dem Bildschirm erscheint, speichert es einen Clip als MP4: Kill, Doppel-Kill, Triple-Kill oder Serie.

## Funktionen

- **Automatische Clips:** Erkennt den Eliminierungs-Banner per Windows-Texterkennung. Mehrere Kills kurz hintereinander landen in einem gemeinsamen Clip.
- **Clip per Taste:** Mit F8 (änderbar) speicherst du jederzeit die letzten Sekunden.
- **Hohe Qualität:** Aufnahme auf der Grafikkarte (NVIDIA NVENC), Bildrate wie dein Monitor, Originalauflösung, Systemsound.
- **Overlay im Spiel:** Zeigt Kills, Serie, Mats (Holz/Stein/Metall), den Aufnahme-Status und „Clip gespeichert“ an. Man klickt durch das Overlay hindurch.
- **Clip-Galerie** mit Vorschaubildern, Start-Animation und automatischen Updates.

## Anti-Cheat

KillClipper liest **nur den Bildschirm**, wie eine Kamera. Es greift nicht auf den Fortnite-Prozess zu, liest keinen Speicher aus und injiziert nichts. Das Overlay ist ein normales, durchsichtiges Windows-Fenster.

## Installation

1. Unter [Releases](https://github.com/Masterman881/KillClipper/releases/latest) die `KillClipper.exe` herunterladen und starten.
2. KillClipper braucht **ffmpeg**. Fehlt es, bietet KillClipper an, es zu installieren (`winget install Gyan.FFmpeg`).
3. Damit du das Overlay siehst, Fortnite im Modus **Fenster-Vollbild** spielen.
4. Einmal unter *Erkennung* und *Overlay* auf „Auswählen …“ klicken und den Bereich des Banners bzw. der Mats aufziehen.

Updates erscheinen in der App unter *Info & Updates*. Sie werden direkt von GitHub geladen und per SHA-256 geprüft.

## Selbst bauen

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

Selbsttest ohne sichtbares Fenster: `KillClipper.exe --selftest bericht.txt`
