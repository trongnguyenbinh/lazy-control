import XCTest

final class TourRun: XCTestCase {
    @MainActor func testLooksAroundWithoutAComputer() {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchArguments = ["-language", "en"]
        app.launch()
        app.buttons["Look around without a computer"].tap()
        let note = app.staticTexts["This is an example. Nothing is sent."]
        XCTAssertTrue(note.waitForExistence(timeout: 5))
        let skip = app.buttons["Skip"]
        XCTAssertTrue(skip.waitForExistence(timeout: 5))
        skip.tap()
        keep(app, "tour-pad")

        app.buttons["Type"].tap()
        let field = app.textViews.matching(NSPredicate(format: "label BEGINSWITH 'Type on'")).firstMatch
        XCTAssertTrue(field.waitForExistence(timeout: 5))
        field.typeText("Hello")
        app.buttons["Send text"].tap()
        XCTAssertTrue(app.staticTexts["Example: nothing was sent"].waitForExistence(timeout: 3))
        keep(app, "tour-type")
        app.buttons["Hide keyboard"].tap()

        app.buttons["Settings"].tap()
        XCTAssertTrue(app.buttons["Privacy"].waitForExistence(timeout: 5))
        XCTAssertTrue(app.buttons["Help"].exists)
        keep(app, "tour-settings")
        app.buttons["Licences"].tap()
        XCTAssertTrue(app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH 'Lazy Control'")).firstMatch.waitForExistence(timeout: 5))
        keep(app, "tour-licences")
        app.swipeDown(velocity: .fast)

        app.buttons["End example"].tap()
        XCTAssertTrue(app.buttons["Enter address"].waitForExistence(timeout: 5))
        XCTAssertFalse(note.exists)
    }

    @MainActor private func keep(_ app: XCUIApplication, _ name: String) {
        let picture = XCTAttachment(screenshot: app.screenshot())
        picture.name = name
        picture.lifetime = .keepAlways
        add(picture)
    }
}
