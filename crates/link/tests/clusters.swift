import Foundation

let steps = try! JSONSerialization.jsonObject(with: FileHandle.standardInput.readDataToEndOfFile()) as! [[String: Any]]
func clusters(_ text: String) -> [String] { text.precomposedStringWithCanonicalMapping.map(String.init) }
let result = steps.map { step -> [String: Any] in
    let text = step["text"] as! String
    let finished = (text as NSString).substring(to: step["finished"] as! Int)
    return ["clusters": clusters(text), "finished": clusters(finished).count]
}
FileHandle.standardOutput.write(try! JSONSerialization.data(withJSONObject: result))
