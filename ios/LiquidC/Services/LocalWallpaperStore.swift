import SwiftUI
import UIKit

/// Gestiona el wallpaper vertical local en el iPhone para que cargue en 0 ms al abrir la app
/// sin consumir cuota de Firebase Storage.
@MainActor
final class LocalWallpaperStore: ObservableObject {
    @Published private(set) var customImage: UIImage?
    @Published var dimmingOpacity: Double = 0.78

    private let wallpaperURL: URL
    private let dimmingKey = "liquidc.wallpaper.dimming"

    init() {
        let docs = FileManager.default.urls(for: .documentDirectory, in: .userDomainMask).first!
        self.wallpaperURL = docs.appendingPathComponent("liquidc_ios_wallpaper.jpg")

        if UserDefaults.standard.object(forKey: dimmingKey) != nil {
            self.dimmingOpacity = UserDefaults.standard.double(forKey: dimmingKey)
        }
        loadFromDisk()
    }

    func loadFromDisk() {
        guard FileManager.default.fileExists(atPath: wallpaperURL.path),
              let data = try? Data(contentsOf: wallpaperURL),
              let img = UIImage(data: data) else {
            customImage = nil
            return
        }
        customImage = img
    }

    func saveWallpaperData(_ data: Data) {
        guard let image = UIImage(data: data),
              let compressed = image.jpegData(compressionQuality: 0.88) else { return }
        try? compressed.write(to: wallpaperURL, options: .atomic)
        customImage = image
    }

    func updateDimming(_ value: Double) {
        dimmingOpacity = min(max(value, 0.45), 0.95)
        UserDefaults.standard.set(dimmingOpacity, forKey: dimmingKey)
    }
}
