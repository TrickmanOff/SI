package local.sigame.room;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.UUID;

/** In-memory session. Publish, submission and polling each see a single round. */
public final class Room {
    private static final int MAX_PLAYERS = 64;
    private static final int MAX_NAME_LENGTH = 40;
    private static final int MAX_STATE_BYTES = 48 * 1024;
    private static final int MAX_EVENT_BYTES = 512;

    private static final long HOST_TIMEOUT_NS = 15_000_000_000L;
    private final java.util.function.LongSupplier clock;
    private long lastHostActivity;
    private final Map<String, String> playerIdsByToken = new LinkedHashMap<>();
    private final Map<String, String> namesById = new LinkedHashMap<>();
    private final Map<String, String> eventsById = new LinkedHashMap<>();
    // Keep arrival times across the simulator's reset when it announces the winner.
    private static final long BUZZ_WINDOW_NS = 1_000_000_000L;
    private final Map<String, Long> presses = new LinkedHashMap<>();
    private int buzzRound = -1;
    private String winner;
    private String hostToken;
    private int round;
    private String state = "{}";
    private boolean open;

    public Room() { this(System::nanoTime); }

    Room(java.util.function.LongSupplier clock) { this.clock = clock; }

    public synchronized JSONObject handle(JSONObject req) throws JSONException {
        String op = req.optString("op");
        if ("join".equals(op)) return join(req);

        String token = req.optString("token");
        boolean host = token.equals(hostToken);
        String id = playerIdsByToken.get(token);
        if (!host && id == null) {
            return error("Войдите в комнату заново").put("expired", true);
        }

        if (host) lastHostActivity = clock.getAsLong();
        switch (op) {
            case "leave":
                if (!host) return error("Только ведущий может освободить место");
                hostToken = null;
                return new JSONObject().put("ok", true);
            case "poll":
                return poll(host, id);
            case "publish":
                return host ? publish(req) : error("Только ведущий может менять состояние игры");
            case "send":
                return host ? error("Отвечать могут только игроки") : send(req, id);
            default:
                return error("Неизвестная команда");
        }
    }

    private JSONObject join(JSONObject req) throws JSONException {
        String role = req.optString("role");
        String token = UUID.randomUUID().toString();
        String id;
        if ("host".equals(role)) {
            long now = clock.getAsLong();
            if (hostToken != null && now - lastHostActivity < HOST_TIMEOUT_NS) {
                return error("Ведущий уже подключён. После отключения подождите до 15 секунд.").put("hostBusy", true);
            }
            lastHostActivity = now;
            JSONObject previous = new JSONObject(state);
            if (previous.optBoolean("simulator")) {
                // A replacement host has no access to the simulator's pending question.
                state = new JSONObject().put("scores", previous.optJSONObject("scores")).toString();
                open = false;
                eventsById.clear();
                resetBuzz();
                round++;
            }
            hostToken = token;
            id = "host";
        } else if ("player".equals(role)) {
            if (namesById.size() >= MAX_PLAYERS) return error("В комнате нет свободных мест");
            if (!(req.opt("name") instanceof String)) return error("Введите имя");
            String name = req.getString("name").replaceAll("[\\p{Z}\\s]+", " ").trim();
            if (name.isEmpty() || name.codePointCount(0, name.length()) > MAX_NAME_LENGTH) {
                return error("Введите имя длиной от 1 до " + MAX_NAME_LENGTH + " символов");
            }
            for (String taken : namesById.values()) {
                if (taken.equalsIgnoreCase(name)) return error("Это имя уже занято");
            }
            id = Integer.toString(namesById.size() + 1);
            playerIdsByToken.put(token, id);
            namesById.put(id, name);
        } else {
            return error("Выберите роль ведущего или игрока");
        }
        return new JSONObject().put("token", token).put("id", id).put("role", role);
    }

    private JSONObject poll(boolean host, String id) throws JSONException {
        JSONArray players = new JSONArray();
        for (Map.Entry<String, String> player : namesById.entrySet()) {
            players.put(new JSONObject().put("id", player.getKey()).put("name", player.getValue()));
        }

        JSONObject result = new JSONObject().put("round", round)
                .put("state", new JSONObject(state)).put("players", players);
        if (host) {
            JSONArray events = new JSONArray();
            for (Map.Entry<String, String> event : eventsById.entrySet()) {
                events.put(new JSONObject().put("id", event.getKey())
                        .put("data", new JSONObject(event.getValue())));
            }
            result.put("events", events);
        }
        Long first = presses.get(winner);
        if (first != null) {
            if (host) {
                JSONArray late = new JSONArray();
                for (Map.Entry<String, Long> press : presses.entrySet()) {
                    long delta = press.getValue() - first;
                    if (!winner.equals(press.getKey()) && delta >= 0 && delta < BUZZ_WINDOW_NS) {
                        late.put(new JSONObject().put("id", press.getKey()).put("lateMs", delta / 1_000_000L));
                    }
                }
                result.put("lateBuzzes", late);
            } else if (!presses.containsKey(id) && eligible(result.getJSONObject("state"), id)) {
                long remaining = BUZZ_WINDOW_NS - (clock.getAsLong() - first);
                if (remaining > 0) result.put("buzzRemainingMs", (remaining + 999_999L) / 1_000_000L);
            }
        }
        return result;
    }

    private void resetBuzz() {
        presses.clear();
        winner = null;
        buzzRound = -1;
    }

    private static boolean eligible(JSONObject current, String id) {
        if (!current.optBoolean("simulator")) return true;
        JSONArray ids = current.optJSONArray("eligible");
        for (int i = 0; ids != null && i < ids.length(); i++) {
            if (id.equals(ids.optString(i))) return true;
        }
        return false;
    }

    private JSONObject publish(JSONObject req) throws JSONException {
        JSONObject next = req.optJSONObject("state");
        if (next == null) return error("Не передано состояние игры");
        String snapshot = next.toString();
        if (snapshot == null || snapshot.getBytes(StandardCharsets.UTF_8).length > MAX_STATE_BYTES) {
            return error("Слишком большое состояние игры");
        }
        boolean reset = Boolean.TRUE.equals(req.opt("reset"));
        String buzzer = next.optString("buzzer", "");
        if (!next.optBoolean("open") && "buzz".equals(next.optString("mode")) && presses.containsKey(buzzer)) {
            winner = buzzer;
        } else if (reset || !"buzz".equals(next.optString("mode")) || winner != null) {
            resetBuzz();
        }
        if (reset) {
            eventsById.clear();
            round++;
        }
        open = Boolean.TRUE.equals(next.opt("open"));
        state = snapshot;
        return new JSONObject().put("round", round);
    }

    private JSONObject send(JSONObject req, String id) throws JSONException {
        Object requestedRound = req.opt("round");
        JSONObject data = req.optJSONObject("data");
        if (winner != null && requestedRound instanceof Number && data != null && Boolean.TRUE.equals(data.opt("value"))
                && (((Number) requestedRound).doubleValue() == buzzRound || ((Number) requestedRound).doubleValue() == round)) {
            // A tap in flight or on the dimmed button is informational only.
            long now = clock.getAsLong();
            if (!presses.containsKey(id) && now - presses.get(winner) < BUZZ_WINDOW_NS && eligible(new JSONObject(state), id)) {
                presses.put(id, now);
            }
            return new JSONObject().put("ok", true).put("ignored", true);
        }
        if (!(requestedRound instanceof Number) || ((Number) requestedRound).doubleValue() != round) {
            return error("Вопрос уже сменился");
        }
        if (!open) return error("Приём ответов закрыт");
        if (eventsById.containsKey(id)) return error("Ваш ответ уже принят");
        if (data == null) return error("Не передан ответ");
        JSONObject current = new JSONObject(state);
        if (current.optBoolean("simulator")) {
            if (!eligible(current, id)) return error("Сейчас вы не можете ответить");
            if ("stakes".equals(current.optString("stage"))) {
                JSONObject limits = current.optJSONObject("limits");
                int max = limits == null ? 0 : limits.optInt(id, 0);
                int stake = data.optInt("value", 0);
                if (stake < 1 || stake > max || !Integer.toString(stake).equals(data.optString("value"))) {
                    return error("Недопустимая ставка");
                }
            } else if ("buzz".equals(current.optString("mode")) && !Boolean.TRUE.equals(data.opt("value"))) {
                return error("Нажмите кнопку ответа");
            }
        }
        String snapshot = data.toString();
        if (snapshot == null || snapshot.getBytes(StandardCharsets.UTF_8).length > MAX_EVENT_BYTES) {
            return error("Слишком большой ответ");
        }
        if ("buzz".equals(current.optString("mode")) && Boolean.TRUE.equals(data.opt("value"))) {
            buzzRound = round;
            presses.put(id, clock.getAsLong());
        }
        eventsById.put(id, snapshot);
        return new JSONObject().put("ok", true);
    }

    private static JSONObject error(String message) throws JSONException {
        return new JSONObject().put("error", message);
    }
}
