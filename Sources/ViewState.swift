import SwiftUI

// Select the State property wrapper explicitly. Some Command Line Tools SDKs
// also export an @State macro without shipping the SwiftUI macro plug-in.
typealias ViewState<Value> = SwiftUI.State<Value>
