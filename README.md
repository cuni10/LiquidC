# LiquidC — Gestión Personal de Actividades (iOS 26 + Windows 11 + Firebase)

Aplicación personal multiplataforma con **dos clientes 100% nativos** (**Swift 6 + SwiftUI para iOS 26+** y **C# .NET 10 + WinUI 3 para Windows 11**), diseñada para **0 ms de latencia percibida (*Optimistic UI*)**, estética **Liquid Glass / In-App Acrylic** sobre base negra (`#000000` / `#08080A`) y acento exclusivo en **`#ccff11`**.

---

## Estructura del Monorepo

* [`assets/`](./assets): Íconos nativos para iOS 26 y Windows 11 (`app.ico`, `app_logo_windows.png`) y wallpaper oscuro predeterminado.
* [`backend/`](./backend): Reglas de seguridad (`firestore.rules`, `storage.rules`) y semilla inicial (`seed/initial_data.json`).
* [`docs/`](./docs): Contrato de sincronización ([`spec/schema.md`](./docs/spec/schema.md)), rutinas base y guía de efectos ([`LIQUID_GLASS_GUIDE.md`](./docs/LIQUID_GLASS_GUIDE.md)).
* [`ios/`](./ios): Cliente nativo **iOS 26+ (Swift 6 + SwiftUI)** con `GlassEffectContainer`, `.glassEffect()` y **Firebase Apple SDK `v13.2.0`**, gestionado mediante `project.yml` (XcodeGen).
* [`windows/`](./windows): Cliente nativo de escritorio en **C# (.NET 10) + WinUI 3** (`LiquidC.Windows`) y script del instalador (`installer/LiquidC.iss`).
* [`dist/windows/`](./dist/windows): Carpeta de salida final local separada en `portable/` (ejecutable autocontenido) e `installer/` (`LiquidC-Setup-x64.exe`).
* [`.github/workflows/`](./.github/workflows): Builds automáticos para iOS (`.ipa` SideStore) y Windows (`.exe` portable).

---

## Características Arquitectónicas Clave

1. **Grilla de Actividad Progresiva (`#ccff11`):** Arranca mostrando un bloque compacto de **2 semanas (14 días)** desde `firstUseDate` y se expande dinámicamente semana a semana hasta alcanzar los **365 días**, con filtrado instantáneo al tocar cualquier categoría.
2. **Corte Lógico de Trasnoche (`04:00 AM`):** Las actividades realizadas entre las `00:00` y las `03:59 AM` computan automáticamente en el día anterior. Solo **Hoy** y **Ayer** son editables; los días anteriores se inspeccionan en modo **solo lectura**.
3. **12 Lecturas por Año + Escritura Atómica:** Los registros diarios se agrupan por mes en `users/{uid}/activity_logs/logs_YYYY_MM` y se actualizan exclusivamente mediante `FieldValue.arrayUnion` / `FieldValue.arrayRemove` sobre `days.<DD>`, evitando condiciones de carrera entre el iPhone y la PC.
4. **Resiliencia gRPC en Windows 11:** `ResilientFirestoreWatcher` renueva el Firebase ID Token cada **50 minutos** y reconecta automáticamente los listeners al volver de suspensión (*Sleep/Resume*) drenando la cola offline local.
