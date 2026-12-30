import XCTest

final class RealRun: XCTestCase {
    @MainActor func testPairSteerTypeAndSendClipboard() {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launch()
        app.buttons["Nhập địa chỉ"].tap()
        let address = app.textFields["Địa chỉ của máy kia"]
        address.tap()
        address.typeText("127.0.0.1:48999")
        app.buttons["Ghép"].tap()
        let match = app.buttons.matching(NSPredicate(format: "label BEGINSWITH 'Khớp'")).firstMatch
        XCTAssertTrue(match.waitForExistence(timeout: 10))
        expectation(for: NSPredicate(format: "isEnabled == true"), evaluatedWith: match)
        waitForExpectations(timeout: 5)
        keep(app, "real-compare")
        match.tap()
        let done = app.buttons["Xong"]
        XCTAssertTrue(done.waitForExistence(timeout: 10))
        keep(app, "real-paired")
        done.tap()
        XCTAssertTrue(app.staticTexts["Mac thử chưa cho phép"].waitForExistence(timeout: 5))
        keep(app, "real-denied")

        let skip = app.buttons["Bỏ qua"]
        XCTAssertTrue(skip.waitForExistence(timeout: 15))
        keep(app, "real-lesson")
        skip.tap()
        let pad = app.descendants(matching: .any)["Bàn di chuột"].firstMatch
        XCTAssertTrue(pad.waitForExistence(timeout: 5))
        XCTAssertFalse(app.buttons["Chuột trái"].exists)
        keep(app, "real-pad")
        let middle = pad.coordinate(withNormalizedOffset: CGVector(dx: 0.4, dy: 0.4))
        middle.press(forDuration: 0.05, thenDragTo: pad.coordinate(withNormalizedOffset: CGVector(dx: 0.7, dy: 0.6)))
        middle.tap()
        pad.doubleTap()
        pad.twoFingerTap()
        pad.pinch(withScale: 2, velocity: 2)
        pad.pinch(withScale: 0.5, velocity: -2)

        app.buttons["Tùy chỉnh"].tap()
        app.switches.matching(NSPredicate(format: "label BEGINSWITH 'Hiện nút chuột'")).firstMatch.switches.firstMatch.tap()
        app.swipeDown(velocity: .fast)
        let left = app.buttons["Chuột trái"]
        XCTAssertTrue(left.waitForExistence(timeout: 5))
        left.press(forDuration: 0.5)
        app.buttons["Chuột phải"].tap()

        app.buttons.matching(NSPredicate(format: "label IN {'Gửi clipboard', 'Dán', 'Paste'}")).firstMatch.tap()
        XCTAssertTrue(app.staticTexts["Đã gửi clipboard sang Mac thử"].waitForExistence(timeout: 5))

        app.buttons["Gõ chữ"].tap()
        let field = app.textViews.matching(NSPredicate(format: "label BEGINSWITH 'Gõ trên'")).firstMatch
        XCTAssertTrue(field.waitForExistence(timeout: 5))
        field.typeText("Tiếng Việt có dấu")
        middle.press(forDuration: 0.05, thenDragTo: pad.coordinate(withNormalizedOffset: CGVector(dx: 0.6, dy: 0.5)))
        XCTAssertTrue(app.keyboards.firstMatch.exists, "the pad works while the keyboard is open")
        keep(app, "real-type")
        app.buttons["Gửi chữ"].doubleTap()
        XCTAssertTrue(app.staticTexts["Đã gửi chữ sang Mac thử"].waitForExistence(timeout: 3))
        let enter = app.buttons["Gửi phím Enter"]
        XCTAssertTrue(enter.waitForExistence(timeout: 3))
        XCTAssertFalse(app.staticTexts["Đã gửi Enter sang Mac thử"].exists, "a double tap on send is no Enter")
        enter.tap()
        XCTAssertTrue(app.staticTexts["Đã gửi Enter sang Mac thử"].waitForExistence(timeout: 3))
        keep(app, "real-enter")
        XCTAssertTrue(app.staticTexts["Đã gửi Enter sang Mac thử"].waitForNonExistence(timeout: 10))
        field.typeText("\n")
        XCTAssertTrue(app.staticTexts["Đã gửi Enter sang Mac thử"].waitForExistence(timeout: 3))
        XCTAssertTrue(enter.exists, "return on an empty field leaves it empty")
        field.typeText("a\nb")
        XCTAssertEqual(field.value as? String, "a\nb")
        app.buttons["Gửi chữ"].tap()
        app.descendants(matching: .any)["Cmd"].firstMatch.tap()
        field.typeText("c")
        XCTAssertTrue(app.staticTexts["Đã gửi Cmd+C sang Mac thử"].waitForExistence(timeout: 3))
        app.buttons["Ẩn bàn phím"].tap()

        XCUIDevice.shared.press(.home)
        sleep(3)
        app.activate()
        XCTAssertTrue(app.buttons["Đổi máy. Đang chọn Mac thử, Đã kết nối"].waitForExistence(timeout: 10))
    }

    @MainActor func testTypesDirectly() {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchArguments = ["-knowsGestures", "YES"]
        app.launch()
        let typing = app.buttons["Gõ chữ"]
        waitUntilEnabled(typing)
        typing.tap()
        let field = app.textViews["Gõ trên Mac thử"]
        XCTAssertTrue(field.waitForExistence(timeout: 5))
        let delete = app.descendants(matching: .any)["Xóa"].firstMatch
        XCTAssertTrue(delete.isHittable)
        let onKeyboard = app.keyboards.keys["delete"]
        XCTAssertTrue(onKeyboard.waitForExistence(timeout: 5))
        onKeyboard.tap()
        delete.press(forDuration: 1)
        keep(app, "real-delete")

        let direct = app.descendants(matching: .any)["Gõ thẳng"].firstMatch
        direct.tap()
        let status = app.descendants(matching: .any)["Đang gõ thẳng sang Mac thử"].firstMatch
        XCTAssertTrue(status.waitForExistence(timeout: 3))
        XCTAssertFalse(field.exists)
        app.descendants(matching: .any)["Ctrl"].firstMatch.tap()
        app.keyboards.keys["b"].tap()
        XCTAssertTrue(app.staticTexts["Đã gửi Ctrl+B sang Mac thử"].waitForExistence(timeout: 3))
        app.keyboards.keys["q"].tap()
        keep(app, "real-direct")
        app.keyboards.keys["space"].tap()
        app.keyboards.keys["space"].tap()
        app.keyboards.buttons["Return"].tap()
        onKeyboard.press(forDuration: 1.5)
        status.typeText("A?đ")

        app.terminate()
        app.launch()
        waitUntilEnabled(typing)
        typing.tap()
        XCTAssertTrue(status.waitForExistence(timeout: 5), "the choice is remembered")
        direct.tap()
        XCTAssertTrue(field.waitForExistence(timeout: 3))
        XCTAssertTrue(app.keyboards.firstMatch.exists)
        delete.press(forDuration: 4)
        keep(app, "real-dropped")
        XCTAssertTrue(field.waitForExistence(timeout: 20), "the page is back after the link is")
        sleep(3)
    }

    @MainActor func testWritesTelexDirectly() throws {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchArguments = ["-knowsGestures", "YES", "-typesDirectly", "YES"]
        app.launch()
        let typing = app.buttons["Gõ chữ"]
        waitUntilEnabled(typing)
        typing.tap()
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        let next = app.keyboards.buttons["emoji"]
        XCTAssertTrue(next.waitForExistence(timeout: 5))
        if next.value as? String == "Tiếng Việt Telex" { next.tap() }
        let lesson = app.buttons["Continue"]
        if lesson.waitForExistence(timeout: 2) { lesson.tap() }
        sleep(1)
        XCTAssertNotEqual(next.value as? String, "Tiếng Việt Telex")
        keep(app, "real-telex")
        for letter in "tieengs" { app.keyboards.keys[String(letter)].tap() }
        app.keyboards.keys["delete"].press(forDuration: 1.5)
        sleep(1)
    }

    @MainActor func testStopsDeletingWhenTheAppIsLeft() {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchArguments = ["-knowsGestures", "YES", "-typesDirectly", "YES"]
        app.launch()
        let typing = app.buttons["Gõ chữ"]
        waitUntilEnabled(typing)
        typing.tap()
        let delete = app.descendants(matching: .any)["Xóa"].firstMatch
        XCTAssertTrue(delete.waitForExistence(timeout: 5))
        delete.press(forDuration: 8)
        XCTAssertNotEqual(app.state, .runningForeground, "another app was opened during the press")
    }

    @MainActor private func waitUntilEnabled(_ button: XCUIElement) {
        expectation(for: NSPredicate(format: "isEnabled == true"), evaluatedWith: button)
        waitForExpectations(timeout: 15)
    }

    @MainActor func testScreensInBothDirections() {
        for (demo, turn) in [("pad", UIDeviceOrientation.landscapeLeft), ("keys", .landscapeLeft), ("full", .landscapeLeft), ("lost", .landscapeLeft), ("type", .landscapeLeft), ("type", .portrait)] {
            let app = XCUIApplication()
            app.launchArguments = ["-demo", demo, "-knowsGestures", "YES"]
            app.launch()
            XCUIDevice.shared.orientation = turn
            sleep(1)
            let name = "\(demo)-\(turn == .portrait ? "dung" : "ngang")"
            if demo == "type" {
                let field = app.textViews.matching(NSPredicate(format: "label BEGINSWITH 'Gõ trên'")).firstMatch
                field.tap()
                sleep(1)
                let keys = app.keyboards.firstMatch.frame
                XCTAssertLessThanOrEqual(field.frame.maxY, keys.minY)
                XCTAssertLessThanOrEqual(app.buttons["Gửi phím Enter"].frame.maxY, keys.minY)
                let pad = app.descendants(matching: .any)["Bàn di chuột"].firstMatch.frame
                XCTAssertGreaterThan(pad.height, 60)
                print("PAD \(name) \(pad)")
            }
            let shot = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
            shot.name = name
            shot.lifetime = .keepAlways
            add(shot)
        }
        XCUIDevice.shared.orientation = .portrait
    }

    @MainActor private func keep(_ app: XCUIApplication, _ name: String) {
        let shot = XCTAttachment(screenshot: app.screenshot())
        shot.name = name
        shot.lifetime = .keepAlways
        add(shot)
    }
}
