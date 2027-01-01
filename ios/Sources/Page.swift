enum Page: Hashable {
    case pad, full, type, keys
}

enum Panel: String, Identifiable {
    case computers, settings, journal, licences

    var id: Self { self }
}
