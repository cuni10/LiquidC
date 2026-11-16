import PhotosUI
import SwiftUI

/// Panel de configuración de Wallpaper Vertical Local (iPhone - 0 ms) y Login con Email/Password en Firebase Auth.
struct AuthSettingsSheet: View {
    @ObservedObject var store: FirestoreManager
    @ObservedObject var wallpaperStore: LocalWallpaperStore

    @Environment(\.dismiss) private var dismiss

    @State private var selectedPhotoItem: PhotosPickerItem?
    @State private var email: String = ""
    @State private var password: String = ""
    @State private var authMessage: String = ""

    var body: some View {
        NavigationStack {
            Form {
                Section("Wallpaper Vertical Local (iPhone · 0 ms)") {
                    PhotosPicker(selection: $selectedPhotoItem, matching: .images) {
                        Label("Elegir imagen vertical de tu galería...", systemImage: "photo.on.rectangle")
                            .foregroundStyle(Color.neonLime)
                    }

                    VStack(alignment: .leading) {
                        Text("Oscurecimiento (Dimming): \(Int(wallpaperStore.dimmingOpacity * 100))%")
                            .font(.caption)
                        Slider(
                            value: Binding(
                                get: { wallpaperStore.dimmingOpacity },
                                set: { wallpaperStore.updateDimming($0) }
                            ),
                            in: 0.45...0.95
                        )
                        .tint(Color.neonLime)
                    }
                }

                Section("Sincronización Cloud Firebase (Email / Password)") {
                    if let currentEmail = store.currentUserEmail {
                        HStack {
                            Image(systemName: "checkmark.seal.fill")
                                .foregroundStyle(Color.neonLime)
                            Text("Conectado como \(currentEmail)")
                                .font(.subheadline)
                        }
                    }

                    TextField("Tu email personal", text: $email)
                        .textInputAutocapitalization(.never)
                        .keyboardType(.emailAddress)

                    SecureField("Contraseña", text: $password)

                    Button("Iniciar Sesión y Sincronizar") {
                        Task {
                            do {
                                try await store.signIn(email: email, password: password)
                                authMessage = "Sesión iniciada y sincronizando en tiempo real."
                            } catch {
                                authMessage = error.localizedDescription
                            }
                        }
                    }
                    .fontWeight(.semibold)
                    .foregroundStyle(Color.neonLime)

                    if !authMessage.isEmpty {
                        Text(authMessage)
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }
            }
            .navigationTitle("Fondo & Cloud")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Listo") { dismiss() }
                        .foregroundStyle(Color.neonLime)
                }
            }
            .onChange(of: selectedPhotoItem) { _, newValue in
                guard let newValue else { return }
                Task {
                    if let data = try? await newValue.loadTransferable(type: Data.self) {
                        wallpaperStore.saveWallpaperData(data)
                    }
                }
            }
        }
        .preferredColorScheme(.dark)
    }
}
