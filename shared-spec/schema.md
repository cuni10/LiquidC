# Contrato de Sincronización Multiplataforma (Swift 6 ↔ C# .NET 10)

Este documento define las invariantes exactas de datos compartidas entre el cliente **iOS 26 (SwiftUI)** y el cliente **Windows 11 (WinUI 3)** sobre **Cloud Firestore**.

## 1. Regla de Día Lógico (`04:00 AM Rollover`)
Ambos clientes aplican el mismo cálculo de fecha lógica:
$$\text{LogicalDate}(t_{\text{local}}) = \text{Date}(t_{\text{local}} - 4\text{ horas})$$
* Si son las `02:45 AM` del martes `2026-11-17`, el día lógico activo es lunes `2026-11-16`.
* Solo se permite mutar (`toggleActivity`) las fechas lógicas correspondientes a:
  * **Hoy** ($\text{LogicalDate}(\text{now})$)
  * **Ayer** ($\text{LogicalDate}(\text{now}) - 1\text{ día}$)
* Cualquier fecha anterior es **estrictamente de solo lectura** en la grilla.

## 2. Rutas en Firestore (`users/{uid}/...`)
1. `users/{uid}/config/main`:
   * `firstUseDate`: `"YYYY-MM-DD"` (define el origen de las primeras 2 semanas de la grilla progresiva).
   * `dayRolloverHour`: `4` (entero).
   * `updatedAt`: ISO-8601 string (`"2026-11-15T20:00:00Z"`).
2. `users/{uid}/categories/{categoryId}`:
   * `id`: string (ej. `"cat_fisica"`).
   * `name`: string.
   * `order`: int.
   * `isArchived`: bool.
   * `createdAt`: ISO-8601 string.
3. `users/{uid}/activities/{activityId}`:
   * `id`: string (ej. `"act_movilidad"`).
   * `categoryId`: string.
   * `name`: string.
   * `order`: int.
   * `hasDetail`: bool.
   * `markdownContent`: string.
   * `attachments`: `Array<{ name: string, url: string, type: string }>`.
   * `isArchived`: bool (*Soft Delete*).
   * `createdAt`: ISO-8601 string.
   * `archivedAt`: ISO-8601 string | null.
4. `users/{uid}/activity_logs/logs_{YYYY_MM}`:
   * `yearMonth`: `"YYYY-MM"`.
   * `days`: Mapa `{ "01": ["act_id_1", ...], "15": ["act_id_2"] }` (claves siempre de 2 dígitos `"01"`..`"31"`).
   * `updatedAt`: ISO-8601 string.

## 3. Regla Atómica para `logs_{YYYY_MM}`
* **Marcar actividad en el día `DD`:**
  * Usar `setData(..., merge: true)` / `SetAsync(..., SetOptions.MergeAll)` con `days: { [DD]: FieldValue.arrayUnion([activityId]) }`.
* **Desmarcar actividad en el día `DD`:**
  * Usar `updateData(["days.\(DD)": FieldValue.arrayRemove([activityId])])` / `UpdateAsync(new FieldPath("days", DD), FieldValue.ArrayRemove(activityId))`.
