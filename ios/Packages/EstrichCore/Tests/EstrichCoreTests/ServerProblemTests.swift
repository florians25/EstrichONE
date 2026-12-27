import Foundation
import Testing
@testable import EstrichCore

@Suite("Serverprobleme: einheitlicher Zustand wie im Web und unter Android")
struct ServerProblemTests {
    @Test("ordnet Fehler den Zuständen zu")
    func mapping() {
        #expect(ServerProblem.of(.offline)?.kind == .unreachable)
        #expect(ServerProblem.of(.offline, deviceOnline: false)?.kind == .offline)
        #expect(ServerProblem.of(.offline, timedOut: true)?.kind == .timeout)
        #expect(ServerProblem.of(.certificateInvalid) == nil)
        #expect(ServerProblem.of(.server(status: 503, code: "MAINTENANCE", message: "Kurze Wartung."))?.text == "Kurze Wartung.")
        #expect(ServerProblem.of(.server(status: 502, code: nil, message: nil))?.kind == .unreachable)
        #expect(ServerProblem.of(.server(status: 504, code: nil, message: nil))?.kind == .unreachable)
        #expect(ServerProblem.of(.server(status: 401, code: nil, message: nil))?.actions == [.signIn])
        #expect(ServerProblem.of(.server(status: 403, code: "FORBIDDEN", message: nil))?.kind == .forbidden)
        #expect(ServerProblem.of(.server(status: 403, code: "PASSWORD_CHANGE_REQUIRED", message: nil)) == nil)
        #expect(ServerProblem.of(.server(status: 404, code: "NOT_FOUND", message: nil))?.kind == .notFound)
        #expect(ServerProblem.of(.server(status: 410, code: nil, message: nil))?.kind == .notFound)
        #expect(ServerProblem.of(.server(status: 422, code: "INVALID", message: "Ungültig")) == nil)
        #expect(ServerProblem.of(.server(status: 409, code: "CONFLICT", message: nil)) == nil)
    }

    @Test("Serverfehler zeigt eine kurze, kopierbare Fehlernummer")
    func serverError() throws {
        let problem = try #require(ServerProblem.of(.server(status: 500, code: "INTERNAL", message: nil),
                                                    requestId: "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"))
        #expect(problem.kind == .serverError)
        #expect(problem.shortRequestId == "4bf92f3577b34da6a3ce929d0e0e4736")
        #expect(problem.actions == [.retry, .copyDetails])
        #expect(problem.keepsLocalDataUsable)
        let details = problem.details(screen: "Bauakte", now: Date(timeIntervalSince1970: 0))
        #expect(details.contains("Fehlernummer: 4bf92f3577b34da6a3ce929d0e0e4736"))
        #expect(details.contains("Status: 500"))
        #expect(details.contains("Bildschirm: Bauakte"))
        #expect(ServerProblem.shortId("abc") == "abc")
        #expect(ServerProblem.shortId(" ") == nil)
        #expect(ServerProblem.serverError(status: 500, requestId: nil).actions == [.retry])
    }

    @Test("Texte sind ruhig, ohne Technik und ohne Gedankenstriche")
    func texts() {
        let all: [ServerProblem] = [.offline(), .unreachable(), .timeout(), .maintenance(nil), .update(targetVersion: "2.4.0"),
                                    .serverError(status: 500, requestId: "x"), .sessionExpired(), .forbidden(), .notFound()]
        for problem in all {
            let text = [problem.title, problem.text, problem.hint].joined(separator: " ")
            #expect(!text.contains(" – "))
            #expect(!text.lowercased().contains("exception"))
            #expect(!text.contains("HTTP"))
        }
        #expect(ServerProblem.update(targetVersion: "2.4.0").title == "Update wird eingespielt")
        #expect(ServerProblem.update(targetVersion: "2.4.0").text.contains("auf Version 2.4.0"))
        #expect(!ServerProblem.notFound().retryable)
        #expect(ServerProblem.autoRetrySeconds(attempt: 0) == 15)
        #expect(ServerProblem.autoRetrySeconds(attempt: 3) == 30)
    }

    @Test("Client merkt sich die Fehlernummer eines Serverfehlers")
    func recordsRequestId() async {
        let transport = RoutingTransport()
        transport.on("GET", "/api/v1/bauakten", reply: .json(
            #"{"title":"Fehler","code":"INTERNAL","traceId":"00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01"}"#, status: 500))
        let api = APIClient(server: Samples.server, transport: transport)
        await #expect(throws: APIError.server(status: 500, code: "INTERNAL", message: "Fehler")) {
            let _: NoContent = try await api.get("bauakten")
        }
        #expect(RecentServerFailure.shared.last?.requestId != nil)
    }

    @Test("Störung des Servers beim Abgleich: eigene Seite, keine Wartung und keine Eingabefehler")
    func systemFailure() {
        let failure = ServerProblem.systemFailure(.server(status: 500, code: "INTERNAL", message: nil), requestId: "abc")
        #expect(failure?.title == "Technische Störung")
        #expect(failure?.keepsLocalDataUsable == true)
        #expect(failure?.actions == [.retry, .copyDetails])
        #expect(ServerProblem.systemFailure(.server(status: 502, code: nil, message: nil), requestId: nil)?.kind == .unreachable)
        #expect(ServerProblem.systemFailure(.server(status: 503, code: "MAINTENANCE", message: nil), requestId: nil) == nil)
        #expect(ServerProblem.systemFailure(.server(status: 422, code: nil, message: nil), requestId: nil) == nil)
        #expect(ServerProblem.systemFailure(.offline, requestId: nil) == nil)
        #expect([0, 1, 2, 3].filter { ServerProblem.opensPage(failures: $0) } == [2])
    }

    @Test("Merker vergisst nichts Aktuelles")
    func recent() {
        let recent = RecentServerFailure()
        #expect(recent.last == nil)
        recent.record(requestId: "abc", timedOut: false)
        #expect(recent.last?.requestId == "abc")
        let problem = ServerProblem.of(.server(status: 500, code: nil, message: nil), recent: recent)
        #expect(problem?.requestId == "abc")
        recent.record(requestId: nil, timedOut: true)
        #expect(ServerProblem.of(.offline, recent: recent)?.kind == .timeout)
    }
}
