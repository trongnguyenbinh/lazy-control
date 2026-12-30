import SwiftUI

struct MainWindow: SwiftUI.View {
    @Bindable var model: Model

    var body: some SwiftUI.View {
        HStack(spacing: 0) {
            sidebar
            Divider()
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    header
                    if let fault = model.fault { Banner(tone: .bad, text: fault) }
                    if !model.snapshot.isSaved { Banner(tone: .bad, text: Texts.unsaved) }
                    page
                }
                .padding(20)
                .frame(maxWidth: .infinity, alignment: .topLeading)
            }
        }
        .foregroundStyle(Theme.text)
        .background(PageBackground())
        .frame(minWidth: 780, minHeight: 600)
    }

    private var sidebar: some SwiftUI.View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 8) {
                if let logo = Brand.logo { Image(nsImage: logo).resizable().frame(width: 32, height: 32).accessibilityHidden(true) }
                Text("Lazy Control").fontWeight(.semibold)
            }
            .padding(.horizontal, 10).padding(.bottom, 10)
            ForEach(MacPage.allCases) { page in
                Button { model.page = page } label: {
                    Label(page.title, systemImage: page.symbol)
                        .frame(maxWidth: .infinity, minHeight: 36, alignment: .leading)
                        .padding(.horizontal, 12)
                        .fontWeight(model.page == page ? .semibold : .regular)
                        .background(model.page == page ? Theme.control : .clear, in: RoundedRectangle(cornerRadius: 10))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(model.page == page ? .isSelected : [])
            }
            Spacer()
        }
        .padding(12)
        .frame(width: 190)
    }

    private var header: some SwiftUI.View {
        HStack {
            Text(model.page.title).font(.title2.weight(.semibold)).accessibilityAddTraits(.isHeader)
            Spacer()
            StatusLine(text: Words.control(model.snapshot), isActive: model.isBusy)
            if model.isBusy {
                Button("Lấy lại chuột phím \(Shortcut.text(model.snapshot.options))", action: model.comeHome).buttonStyle(LazyButton(look: .primary))
            }
        }
        .frame(minHeight: Theme.touch)
    }

    @ViewBuilder private var page: some SwiftUI.View {
        switch model.page {
        case .devices: DevicesPage(model: model)
        case .pair:
            TrustBanner(model: model)
            PairingPage(snapshot: model.snapshot, ownAddress: model.ownAddress, actions: model.pairing)
        case .rights: RightsPage(model: model)
        case .keys: KeysPage(model: model)
        case .setup: SetupPage(model: model)
        case .journal: JournalPage(model: model)
        }
    }
}

enum Words {
    static func control(_ snapshot: Snapshot) -> String {
        switch snapshot.control {
        case .here where snapshot.isFinishing: "Đang gõ nốt chữ vừa nhận"
        case .here: "Chuột phím đang ở máy này"
        case let .there(_, name): "Đang điều khiển \(name)"
        case let .guest(_, name): "\(name) đang điều khiển máy này"
        }
    }

    static func sides(_ side: Side) -> (there: String, back: String) {
        switch side {
        case .left: ("trái", "phải")
        case .right: ("phải", "trái")
        case .top: ("trên", "dưới")
        case .bottom: ("dưới", "trên")
        }
    }

    static func symbol(_ kind: DeviceKind) -> String { kind == .phone ? "iphone" : "desktopcomputer" }
}

struct TrustBanner: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        if case let .guest(_, name) = model.snapshot.control {
            Banner(tone: .warning, text: "\(name) đang điều khiển máy này nên chưa ghép máy và chưa bật thêm quyền được. Tắt quyền thì lúc nào cũng được.") {
                Button("Lấy lại chuột phím", action: model.comeHome).buttonStyle(LazyButton())
            }
        } else if model.snapshot.trustWaitSeconds > 0 {
            Banner(tone: .plain, text: "Khóa an toàn, không phải lỗi: vừa có máy khác điều khiển máy này. Chuột phím và kết nối vẫn dùng bình thường. Chờ \(model.snapshot.trustWaitSeconds) giây nữa thì ghép máy và bật quyền được. Tắt quyền thì lúc nào cũng được.")
        }
    }
}

struct DevicesPage: SwiftUI.View {
    let model: Model
    @State private var removing: DeviceView?

    var body: some SwiftUI.View {
        if model.system.missing > 0 {
            Banner(tone: .warning, text: "Còn thiếu \(model.system.missing) quyền của macOS nên chưa dùng chung chuột phím được.") {
                Button("Mở Thiết lập") { model.page = .setup }.buttonStyle(LazyButton())
            }
        }
        ForEach(model.computers, id: \.id) { place($0) }
        Card(spacing: 0) {
            Text("Thiết bị đã ghép").font(.headline).padding(.bottom, 6)
            if model.snapshot.devices.isEmpty { Text("Chưa ghép thiết bị nào.").padding(.vertical, 10) }
            ForEach(model.snapshot.devices, id: \.id) { device in
                Divider()
                HStack {
                    RowLabel(
                        symbol: Words.symbol(device.kind), title: device.name,
                        hint: Texts.link(device) + (device.kind == .phone && device.link == .connected ? ", khi app đang mở" : ""))
                    Button("Quyền") {
                        model.rightsOf = device.id
                        model.page = .rights
                    }
                    .buttonStyle(LazyButton()).accessibilityLabel("Quyền của \(device.name)")
                    Button("Bỏ ghép") { removing = device }.buttonStyle(LazyButton(look: .quiet)).accessibilityLabel("Bỏ ghép \(device.name)")
                }
                .padding(.vertical, 8)
            }
            Divider()
            Button { model.page = .pair } label: { Label("Thêm máy", systemImage: "plus") }.buttonStyle(LazyButton()).padding(.top, 10)
        }
        .confirmationDialog("Bỏ ghép \(removing?.name ?? "")?", isPresented: Binding(get: { removing != nil }, set: { if !$0 { removing = nil } })) {
            Button("Bỏ ghép", role: .destructive) { if let removing { model.forget(removing.id) } }
            Button("Hủy", role: .cancel) {}
        } message: {
            Text("Muốn dùng lại thì phải ghép và bật quyền từ đầu.")
        }
    }

    private func place(_ device: DeviceView) -> some SwiftUI.View {
        Card {
            DeviceMap(own: model.snapshot.name, device: device) { model.put(device.id, $0) }
            if let side = device.side {
                let words = Words.sides(side)
                Text("Đẩy chuột qua mép **\(words.there)** của \(model.snapshot.name) để sang \(device.name). Đẩy qua mép **\(words.back)** của \(device.name) để về.")
            }
            HStack {
                RowLabel(symbol: "arrow.up.and.down.and.arrow.left.and.right", title: "Vị trí của \(device.name)", hint: "Kéo màn hình, bấm nút, hoặc chọn nó rồi dùng phím mũi tên.")
                Picker("Vị trí của \(device.name)", selection: Binding(get: { device.side }, set: { if let side = $0 { model.put(device.id, side) } })) {
                    Text("Trái").tag(Side?.some(.left))
                    Text("Trên").tag(Side?.some(.top))
                    Text("Phải").tag(Side?.some(.right))
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
            }
            if device.permission == .denied {
                Banner(tone: .plain, text: "\(device.name) chưa cho máy này điều khiển. Trên máy đó, bật quyền Được điều khiển máy này cho \(model.snapshot.name).")
            }
        }
    }
}

struct RightsPage: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        TrustBanner(model: model)
        if let device = model.snapshot.devices.first(where: { $0.id == model.rightsOf }) ?? model.snapshot.devices.first {
            if model.snapshot.devices.count > 1 {
                Picker("Thiết bị", selection: Binding(get: { device.id }, set: { model.rightsOf = $0 })) {
                    ForEach(model.snapshot.devices, id: \.id) { Label($0.name, systemImage: Words.symbol($0.kind)).tag($0.id) }
                }
                .pickerStyle(.segmented).labelsHidden().fixedSize()
            }
            Card(spacing: 0) {
                Text(device.name).font(.headline).padding(.bottom, 6)
                let isPhone = device.kind == .phone
                right(device, \.controls, "cursorarrow", "Được điều khiển máy này", isPhone
                    ? "Bàn di chuột và bàn phím trên iPhone dùng được như đang ngồi trước máy này."
                    : "Chuột và bàn phím của máy đó dùng được như đang ngồi trước máy này.")
                right(device, \.getsClipboard, "square.and.arrow.up.on.square", "Nhận nội dung copy từ máy này", isPhone
                    ? "Chỉ chữ, và chỉ khi app trên iPhone đang mở."
                    : "Chỉ chữ. Nội dung được trình quản lý mật khẩu đánh dấu riêng tư thì không gửi.")
                right(device, \.sendsClipboard, "square.and.arrow.down.on.square", "Gửi nội dung copy sang máy này", isPhone
                    ? "Chỉ khi bấm Gửi clipboard trên iPhone."
                    : "Chỉ chữ, tự động khi copy ở máy đó.")
            }
            if device.rights.getsClipboard, !model.system.clipboard {
                Banner(tone: .warning, text: "macOS chưa cho app tự đọc clipboard, nên nội dung copy ở đây chưa gửi đi.") {
                    Button("Mở Thiết lập") { model.page = .setup }.buttonStyle(LazyButton())
                }
            }
        } else {
            Card { Text("Chưa ghép thiết bị nào.") }
        }
    }

    private func right(_ device: DeviceView, _ path: WritableKeyPath<Rights, Bool>, _ symbol: String, _ title: String, _ hint: String) -> some SwiftUI.View {
        VStack(spacing: 0) {
            Divider()
            Toggle(isOn: Binding(get: { device.rights[keyPath: path] }, set: {
                var rights = device.rights
                rights[keyPath: path] = $0
                model.allow(device.id, rights)
            })) { RowLabel(symbol: symbol, title: title, hint: hint) }
            .toggleStyle(.switch)
            .tint(Theme.accent)
            .disabled(model.snapshot.trustWaitSeconds > 0 && !device.rights[keyPath: path])
            .padding(.vertical, 10)
        }
    }
}

struct KeysPage: SwiftUI.View {
    let model: Model
    @State private var monitor: Any?

    var body: some SwiftUI.View {
        let options = model.snapshot.options
        Card {
            HStack {
                RowLabel(symbol: "arrow.uturn.backward", title: "Lấy lại chuột phím", hint: monitor == nil
                    ? "Dùng được cả khi đang điều khiển máy khác và khi bị điều khiển."
                    : "Nhấn tổ hợp mới, gồm ít nhất 2 phím bổ trợ và 1 chữ hoặc số. Esc để thôi.")
                Text(monitor == nil ? Shortcut.text(options) : "Đang chờ phím…")
                    .padding(.horizontal, 10).padding(.vertical, 4)
                    .background(Theme.control, in: RoundedRectangle(cornerRadius: 8))
                    .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line))
                Button(monitor == nil ? "Đổi" : "Thôi") { monitor == nil ? record() : stop() }.buttonStyle(LazyButton())
            }
            Divider()
            Toggle(isOn: Binding(get: { options.swapsCommand }, set: { change { $0.swapsCommand = $1 } ($0) })) {
                RowLabel(symbol: "command", title: "Đổi Cmd và Ctrl khi sang máy khác", hint: options.swapsCommand
                    ? "Cmd+C trên bàn phím Mac thành Ctrl+C trên Ubuntu." : "Phím gửi sang đúng như trên bàn phím Mac.")
            }
            .toggleStyle(.switch).tint(Theme.accent)
            Divider()
            HStack {
                RowLabel(symbol: "speedometer", title: "Tốc độ con trỏ trên máy khác", hint: "100% là giữ nguyên.")
                Slider(value: Binding(get: { Double(options.speedPercent) }, set: { change { $0.speedPercent = $1 } (UInt32($0)) }), in: 50...200, step: 10)
                    .frame(width: 220).tint(Theme.accent).accessibilityLabel("Tốc độ con trỏ trên máy khác")
                Text("\(options.speedPercent)%").monospacedDigit().frame(width: 48, alignment: .trailing)
            }
        }
        .onDisappear(perform: stop)
        ForEach(model.computers, id: \.id) { ShortcutTable(model: model, device: $0) }
    }

    private func change<Value>(_ apply: @escaping (inout Options, Value) -> Void) -> (Value) -> Void {
        { value in
            var options = model.snapshot.options
            apply(&options, value)
            model.set(options)
        }
    }

    private func record() {
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.keyCode == 53 {
                stop()
            } else if let read = Shortcut.read(event) {
                change { ($0.shortcutModifiers, $0.shortcutUsage) = $1 } (read)
                stop()
            }
            return nil
        }
    }

    private func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }
}

struct JournalPage: SwiftUI.View {
    let model: Model
    @State private var lines: [JournalLine] = []
    @State private var text = ""
    @State private var isDetailed = false

    var body: some SwiftUI.View {
        JournalView(lines: lines, text: text, fileName: "lazy-control-nhat-ky-mac.json")
            .task {
                while !Task.isCancelled {
                    (lines, text, isDetailed) = (model.journal, model.journalText, model.isDetailed)
                    try? await Task.sleep(for: .seconds(2))
                }
            }
        Card {
            Toggle(isOn: Binding(get: { isDetailed }, set: {
                model.setDetailed($0)
                isDetailed = $0
            })) {
                RowLabel(symbol: "ladybug", title: "Ghi chi tiết chuột để tìm lỗi", hint: "Tự tắt sau 1 giờ. Ghi vị trí và quãng di chuột vào file riêng, không nằm trong file xuất.")
            }
            .toggleStyle(.switch).tint(Theme.accent)
        }
    }
}

struct SetupPage: SwiftUI.View {
    let model: Model

    var body: some SwiftUI.View {
        Text("macOS cần cho phép hai việc trong Cài đặt hệ thống, phần Quyền riêng tư và bảo mật. Xong thì quay lại đây, trạng thái tự cập nhật.")
        Card(spacing: 0) {
            row(model.system.input, "keyboard", "Giám sát đầu vào", "Input Monitoring. Để biết chuột chạm mép và gửi phím sang máy kia.", "Privacy_ListenEvent")
            Divider()
            row(model.system.control, "cursorarrow", "Cho app điều khiển máy tính", "Tên mục khác nhau theo bản macOS, thường là Trợ năng (Accessibility). Để máy kia và iPhone dùng được chuột phím ở đây.", "Privacy_Accessibility")
            Divider()
            row(model.system.clipboard, "doc.on.clipboard", "Tự đọc clipboard", "Không bắt buộc. Chỉ cần khi muốn nội dung copy ở đây tự sang máy khác. Chọn Luôn cho phép.", "Privacy_Pasteboard")
        }
        if model.system.missing > 0 {
            Banner(tone: .warning, text: "Còn \(model.system.missing) mục chưa bật.")
        } else {
            Banner(tone: .good, text: "Đủ quyền.") { Button("Về Thiết bị") { model.page = .devices }.buttonStyle(LazyButton()) }
        }
    }

    private func row(_ isOn: Bool, _ symbol: String, _ title: String, _ hint: String, _ pane: String) -> some SwiftUI.View {
        HStack {
            RowLabel(symbol: symbol, title: title, hint: hint)
            StatusLine(text: isOn ? "Đã bật" : "Chưa bật", isActive: isOn)
            Button("Mở Cài đặt") {
                guard let page = URL(string: "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?\(pane)") else { return }
                NSWorkspace.shared.open(page)
            }
            .buttonStyle(LazyButton(look: isOn ? .plain : .primary)).accessibilityLabel("Mở Cài đặt cho \(title)")
        }
        .padding(.vertical, 10)
    }
}
