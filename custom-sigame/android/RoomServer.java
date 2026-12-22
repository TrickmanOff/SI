package local.sigame.room;

import fi.iki.elonen.NanoHTTPD;
import java.io.DataInputStream;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import org.json.JSONObject;

/** Wi-Fi only. Serves the selected game file and a single room API. */
final class RoomServer extends NanoHTTPD {
    private final String page;
    private final Room room;
    private final String authority;
    private final HashMap<String,Integer> attempts = new HashMap<>();
    private long window;

    RoomServer(String address, String page, Room room) {
        super(address, 8787);
        this.page = page;
        this.room = room;
        authority = address + ":8787";
        setAsyncRunner(new DefaultAsyncRunner() {
            @Override public synchronized void exec(ClientHandler handler) {
                if (getRunning().size() >= 80) handler.close();
                else super.exec(handler);
            }
        });
    }

    private synchronized boolean limited(String ip) {
        long now = System.nanoTime() / 60000000000L;
        if (window != now) {
            attempts.clear();
            window = now;
        }
        return attempts.merge(ip, 1, Integer::sum) > 20;
    }

    private Response reply(String mime, String body) {
        Response response = newFixedLengthResponse(Response.Status.OK, mime + "; charset=utf-8", body);
        response.addHeader("Cache-Control", "no-store");
        response.addHeader("Content-Security-Policy", "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'");
        response.addHeader("X-Content-Type-Options", "nosniff");
        response.closeConnection(true);
        return response;
    }

    @Override public Response serve(IHTTPSession session) {
        try {
            String origin = session.getHeaders().get("origin");
            if (!authority.equals(session.getHeaders().get("host")) ||
                    (origin != null && !origin.equals("http://" + authority))) {
                return reply("application/json", "{\"error\":\"Неверный адрес\"}");
            }
            if (session.getMethod() == Method.GET && session.getUri().equals("/")) {
                return reply("text/html", page);
            }
            if (session.getMethod() != Method.POST || !session.getUri().equals("/api") ||
                    !session.getHeaders().getOrDefault("content-type", "").startsWith("application/json")) {
                return newFixedLengthResponse(Response.Status.NOT_FOUND, "text/plain", "");
            }
            int size = Integer.parseInt(session.getHeaders().get("content-length"));
            if (size < 2 || size > 65536) throw new IllegalArgumentException();
            byte[] body = new byte[size];
            new DataInputStream(session.getInputStream()).readFully(body);
            JSONObject req = new JSONObject(new String(body, StandardCharsets.UTF_8));
            if ("join".equals(req.optString("op")) && limited(session.getRemoteIpAddress())) {
                return reply("application/json", "{\"error\":\"Слишком много попыток. Подождите минуту.\"}");
            }
            return reply("application/json", room.handle(req).toString());
        } catch (Exception | StackOverflowError badRequest) {
            return reply("application/json", "{\"error\":\"Проверьте запрос\"}");
        }
    }
}
