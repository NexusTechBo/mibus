# Íconos de MiBus

| Carpeta | App | Archivos |
|---|---|---|
| `pasajero/` | MiBus (Android + iOS) | `icon.png` 1024×1024 sin transparencia (iOS y Android antiguo) · `adaptive_foreground.png` 1024×1024 con transparencia (Android adaptativo) |
| `chofer/` | MiBus Chofer (Android) | igual que arriba |
| `web/` | MiBus Central (Angular) | `favicon.svg`, `favicon.ico`, `icon-32.png`, `icon-192.png`, `icon-512.png` |
| `src/` | Fuentes SVG editables | |

Fondos del ícono adaptativo: pasajero `#0E6B55`, chofer `#0F1A17`.

## Flutter (paquete `flutter_launcher_icons`)

La configuración vigente está en el `pubspec.yaml` de cada app; esto es la referencia. `adaptive_icon_foreground_inset: 0` porque los SVG ya vienen reducidos a la zona segura. En el pasajero, tras regenerar, revertir `ios/Runner.xcodeproj/project.pbxproj` (ver `docs/05-apps-moviles.md`).

Copia la carpeta de cada app a `assets/icon/` y agrega en su `pubspec.yaml`:

**mobile/pasajero/pubspec.yaml**
```yaml
dev_dependencies:
  flutter_launcher_icons: ^0.14.4

flutter_launcher_icons:
  android: true
  ios: true
  remove_alpha_ios: true
  image_path: "assets/icon/icon.png"
  adaptive_icon_background: "#0E6B55"
  adaptive_icon_foreground: "assets/icon/adaptive_foreground.png"
  adaptive_icon_foreground_inset: 0
  min_sdk_android: 24
```

**mobile/chofer/pubspec.yaml**
```yaml
dev_dependencies:
  flutter_launcher_icons: ^0.14.4

flutter_launcher_icons:
  android: true
  ios: false
  image_path: "assets/icon/icon.png"
  adaptive_icon_background: "#0F1A17"
  adaptive_icon_foreground: "assets/icon/adaptive_foreground.png"
  adaptive_icon_foreground_inset: 0
  min_sdk_android: 24
```

Luego, en cada app: `dart run flutter_launcher_icons`

## Angular

Copia `favicon.svg` y `favicon.ico` de `web/` a `frontend/public/`. El `apple-touch-icon.png` (180×180) se genera desde `web/icon-192.png` rellenando las esquinas transparentes con `#0E6B55`, porque iOS las pinta de negro. En `src/index.html`:
```html
<link rel="icon" type="image/svg+xml" href="favicon.svg">
<link rel="icon" type="image/x-icon" href="favicon.ico">
<link rel="apple-touch-icon" href="apple-touch-icon.png">
```
