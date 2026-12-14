# LiquidC — Gestión Personal de Actividades (iOS 26 + Windows 11 + Firebase)

Aplicación personal multiplataforma con **dos clientes 100% nativos** (**Swift 6 + SwiftUI para iOS 26+** y **C# .NET 10 + WinUI 3 para Windows 11**), diseñada para **0 ms de latencia percibida (*Optimistic UI*)**, estética **Liquid Glass / In-App Acrylic** sobre base negra (`#000000` / `#08080A`) y acento exclusivo en **`#ccff11`**.

---

## Estructura del Repositorio

```text
LiquidC/
├── .github/workflows/       # CI/CD: build automático de .ipa (iOS 26) y .exe portable (Windows 11)
├── assets/                  # Íconos nativos (app.ico, app_logo_windows.png) y wallpaper oscuro
├── backend/                 # Reglas de seguridad Firestore/Storage y seed inicial (initial_data.json)
├── docs/                    # Contrato de datos (spec/schema.md), rutinas y guía Liquid Glass
├── ios/                     # Cliente nativo iOS 26+ (Swift 6 + SwiftUI + XcodeGen)
├── windows/                 # Cliente nativo Windows 11 (.NET 10 + WinUI 3) e instalador (LiquidC.iss)
├── scripts/                 # Automatización local (build-release.ps1)
└── release/                 # Carpeta local unificada de salidas finales (ignorada en Git)
    ├── ios/                 # LiquidC.ipa descargado desde GitHub Actions
    └── windows/
        ├── portable/        # LiquidC/ autocontenido + LiquidC-Windows-Portable-x64.zip
        └── installer/       # LiquidC-Setup-x64.exe
```

Para regenerar toda la carpeta `release/` (compilar portable + `.zip` + instalador Windows y descargar el último `.ipa` de iOS desde GitHub Actions):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

---

## Características Arquitectónicas Clave

1. **Grilla de Actividad Progresiva (`#ccff11`):** Arranca mostrando un bloque compacto de **2 semanas (14 días)** desde `firstUseDate` y se expande dinámicamente semana a semana hasta alcanzar los **365 días**, con filtrado instantáneo al tocar cualquier categoría.
2. **Corte Lógico de Trasnoche (`04:00 AM`):** Las actividades realizadas entre las `00:00` y las `03:59 AM` computan automáticamente en el día anterior. Solo **Hoy** y **Ayer** son editables; los días anteriores se inspeccionan en modo **solo lectura**.
3. **12 Lecturas por Año + Escritura Atómica:** Los registros diarios se agrupan por mes en `users/{uid}/activity_logs/logs_YYYY_MM` y se actualizan exclusivamente mediante `FieldValue.arrayUnion` / `FieldValue.arrayRemove` sobre `days.<DD>`, evitando condiciones de carrera entre el iPhone y la PC.
4. **Resiliencia gRPC en Windows 11:** `ResilientFirestoreWatcher` renueva el Firebase ID Token cada **50 minutos** y reconecta automáticamente los listeners al volver de suspensión (*Sleep/Resume*) drenando la cola offline local.
