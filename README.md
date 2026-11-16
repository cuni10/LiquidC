# LiquidC — Gestión Personal de Actividades (iOS 26 + Windows 11 + Firebase)

Aplicación personal multiplataforma con **dos clientes 100% nativos** (**Swift 6 + SwiftUI para iOS 26+** y **C# .NET 10 + WinUI 3 para Windows 11**), diseñada para **0 ms de latencia percibida (*Optimistic UI*)**, estética **Liquid Glass / In-App Acrylic** sobre base negra (`#000000` / `#08080A`) y acento exclusivo en **`#ccff11`**.

---

## Estructura del Monorepo

* [`backend/`](./backend): Reglas de seguridad (`firestore.rules`, `storage.rules`) y semilla inicial (`seed/initial_data.json`) con las 3 categorías (*Actividad Física*, *PC / Creación y Desarrollo*, *Estudio*) y las 9 actividades iniciales.
* [`shared-spec/`](./shared-spec): Contrato de sincronización ([`schema.md`](./shared-spec/schema.md)) y plantillas Markdown de las rutinas ([`movilidad.md`](./shared-spec/routines/movilidad.md) y [`ejercicio_casa.md`](./shared-spec/routines/ejercicio_casa.md)).
* [`windows/`](./windows): Cliente nativo de escritorio en **C# (.NET 10) + WinUI 3** configurado como ejecutable portable (`<WindowsPackageType>None</WindowsPackageType>` y `<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>`).
* [`ios/`](./ios): Cliente nativo **iOS 26+ (Swift 6 + SwiftUI)** con `GlassEffectContainer`, `.glassEffect()` y **Firebase Apple SDK `v13.2.0`** vía Swift Package Manager, gestionado mediante `project.yml` (XcodeGen).
* [`.github/workflows/`](./.github/workflows):
  * [`ios-sidestore-ipa.yml`](./.github/workflows/ios-sidestore-ipa.yml): Compila automáticamente en `macos-latest` con Xcode 26 y empaqueta `LiquidC.ipa` listo para instalar mediante **SideStore**.
  * [`windows-portable-exe.yml`](./.github/workflows/windows-portable-exe.yml): Compila y publica el `.exe` portable autocontenido para Windows 11 (`win-x64`).
* [`assets/`](./assets): Íconos nativos (`#000000` + `#ccff11`) para iOS 26 y Windows 11 (`.ico`) y wallpaper oscuro predeterminado.
* [`mcp-server/`](./mcp-server): Microservicio **MCP (Model Context Protocol)** para interactuar con la base de datos de LiquidC desde **Gemini** en lenguaje natural.

---

## Características Arquitectónicas Clave

1. **Grilla de Actividad Progresiva (`#ccff11`):** Arranca mostrando un bloque compacto de **2 semanas (14 días)** desde `firstUseDate` y se expande dinámicamente semana a semana hasta alcanzar los **365 días**, con filtrado instantáneo al tocar cualquier categoría.
2. **Corte Lógico de Trasnoche (`04:00 AM`):** Las actividades realizadas entre las `00:00` y las `03:59 AM` computan automáticamente en el día anterior. Solo **Hoy** y **Ayer** son editables; los días anteriores se inspeccionan en modo **solo lectura**.
3. **12 Lecturas por Año + Escritura Atómica:** Los registros diarios se agrupan por mes en `users/{uid}/activity_logs/logs_YYYY_MM` y se actualizan exclusivamente mediante `FieldValue.arrayUnion` / `FieldValue.arrayRemove` sobre `days.<DD>`, evitando condiciones de carrera entre el iPhone y la PC.
4. **Resiliencia gRPC en Windows 11:** `ResilientFirestoreWatcher` renueva el Firebase ID Token cada **50 minutos** y reconecta automáticamente los listeners al volver de suspensión (*Sleep/Resume*) drenando la cola offline local.
