package local.sigame.room;

import org.json.JSONObject;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

/** Run with a JVM implementation of Android org.json on the class path. */
public final class RoomTest {
    private static long now;
    private static final Room room = new Room(() -> now);

    private static JSONObject join(String role, String name) throws Exception {
        return room.handle(new JSONObject().put("op", "join").put("role", role)
                .put("name", name));
    }

    private static JSONObject request(String op, String token) throws Exception {
        return new JSONObject().put("op", op).put("token", token);
    }

    private static JSONObject poll(String token) throws Exception {
        return room.handle(request("poll", token));
    }

    private static JSONObject publish(String token, boolean reset, Object open) throws Exception {
        return room.handle(request("publish", token).put("reset", reset)
                .put("state", new JSONObject().put("open", open)));
    }

    private static JSONObject send(String token, int round, String answer) throws Exception {
        return room.handle(request("send", token).put("round", round)
                .put("data", new JSONObject().put("answer", answer)));
    }

    private static void check(boolean result) {
        if (!result) throw new AssertionError();
    }

    public static void main(String[] args) throws Exception {
        check(join("player", " ").has("error"));
        String host = join("host", "").getString("token");
        JSONObject player = join("player", "Иван");
        String token = player.getString("token");
        check(join("player", " иВАН ").has("error"));
        check(poll(host).getInt("round") == 0);
        check(poll("bad").getBoolean("expired"));
        check(publish(token, true, true).has("error"));
        check(send(token, 0, "Россия").has("error"));
        check(publish(host, true, "true").getInt("round") == 1);
        check(send(token, 1, "Россия").has("error"));
        check(publish(host, false, true).getInt("round") == 1);
        check(send(host, 1, "Россия").has("error"));
        check(send(token, 0, "Россия").has("error"));
        check(send(token, 1, "я".repeat(256)).has("error"));

        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            Future<JSONObject> a = pool.submit(() -> send(token, 1, "Россия"));
            Future<JSONObject> b = pool.submit(() -> send(token, 1, "Россия"));
            check(a.get().optBoolean("ok") != b.get().optBoolean("ok"));
        } finally {
            pool.shutdownNow();
        }

        check(!poll(token).has("events"));
        check(!poll(token).toString().contains("Россия"));
        check(poll(token).getJSONArray("players").getJSONObject(0).length() == 2);
        check(publish(host, false, false).getInt("round") == 1);
        check(poll(host).getJSONArray("events").length() == 1);
        JSONObject event = poll(host).getJSONArray("events").getJSONObject(0);
        check(event.getString("id").equals(player.getString("id")));
        check(event.getJSONObject("data").getString("answer").equals("Россия"));
        check(publish(host, true, "x".repeat(48 * 1024)).has("error"));
        check(poll(host).getJSONArray("events").length() == 1);
        check(publish(host, true, true).getInt("round") == 2);
        check(poll(host).getJSONArray("events").length() == 0);
        check(send(token, 1, "Россия").has("error"));
        check(send(token, 2, "Россия").getBoolean("ok"));
        check(join("host", "").getBoolean("hostBusy"));
        check(poll(host).getInt("round") == 2);
        JSONObject takeover = new JSONObject().put("op", "join").put("role", "host")
                .put("takeOver", true);
        check(room.handle(takeover).has("error"));
        check(poll(host).getInt("round") == 2);
        check(room.handle(request("leave", token)).has("error"));
        now += 14_000_000_000L;
        check(room.handle(takeover).getBoolean("hostBusy"));
        check(poll(host).getInt("round") == 2);
        now += 2_000_000_000L;
        check(room.handle(takeover).getBoolean("hostBusy"));
        now += 14_000_000_000L;
        String next = join("host", "").getString("token");
        String id = player.getString("id");
        JSONObject state = new JSONObject().put("simulator", true).put("open", true)
                .put("stage", "stakes").put("mode", "stake")
                .put("limits", new JSONObject().put(id, 30))
                .put("eligible", new org.json.JSONArray().put(id));
        JSONObject update = request("publish", next).put("state", state).put("reset", true);
        check(room.handle(update).getInt("round") == 3);
        String other = join("player", "Вера").getString("token");
        check(send(other, 3, "10").has("error"));
        JSONObject data = new JSONObject();
        JSONObject bid = request("send", token).put("round", 3).put("data", data);
        for (String invalid : new String[]{"0","31","1.5","1e1"}) {
            data.put("value", invalid);
            check(room.handle(bid).has("error"));
        }
        data.put("value", "30");
        check(room.handle(bid).getBoolean("ok"));
        state.put("stage", "ask").put("mode", "buzz");
        check(room.handle(update).getInt("round") == 4);
        bid.put("round", 4);
        check(room.handle(bid).has("error"));
        data.put("value", true);
        check(room.handle(bid).getBoolean("ok"));
        check(poll(host).getBoolean("expired"));
        check(room.handle(request("leave", next)).getBoolean("ok"));
        String browser = join("host", "").getString("token");
        check(poll(next).getBoolean("expired"));
        check(!poll(browser).getJSONObject("state").has("simulator"));
        check(poll(browser).getJSONArray("events").length() == 0);
        check(send(token, 5, "Россия").has("error"));
        testLateBuzz(browser);
        System.out.println("RoomTest passed");
    }

    private static JSONObject buzz(String token, int round) throws Exception {
        return room.handle(request("send", token).put("round", round)
                .put("data", new JSONObject().put("value", true)));
    }

    private static void testLateBuzz(String host) throws Exception {
        String[] tokens = new String[5];
        org.json.JSONArray eligible = new org.json.JSONArray();
        for (int i = 0; i < tokens.length; i++) {
            JSONObject player = join("player", "Buzz " + i);
            eligible.put(player.getString("id"));
            tokens[i] = player.getString("token");
        }
        JSONObject state = new JSONObject().put("mode", "buzz").put("simulator", true)
                .put("open", true).put("eligible", eligible);
        JSONObject publish = request("publish", host).put("reset", true).put("state", state);
        int start = room.handle(publish).getInt("round");
        check(buzz(tokens[0], start).getBoolean("ok"));
        now += 30_000_000L;
        check(buzz(tokens[1], start).getBoolean("ok"));
        state.put("open", false).put("buzzer", eligible.getString(0));
        int closed = room.handle(publish).getInt("round");
        check(!poll(tokens[0]).has("buzzRemainingMs"));
        check(poll(tokens[2]).getInt("buzzRemainingMs") == 970);
        now += 470_000_000L;
        check(buzz(tokens[2], start).getBoolean("ignored")); // In flight before the update.
        check(!poll(tokens[2]).has("buzzRemainingMs"));
        now += 499_999_999L;
        check(buzz(tokens[2], closed).getBoolean("ignored")); // No second notification.
        check(buzz(tokens[3], closed).getBoolean("ignored")); // Dimmed button.
        now++;
        check(buzz(tokens[4], closed).getBoolean("ignored")); // Exactly 1 s is too late.
        JSONObject result = poll(host);
        check(result.getJSONArray("events").length() == 0);
        org.json.JSONArray late = result.getJSONArray("lateBuzzes");
        check(late.length() == 3);
        check(late.getJSONObject(0).getInt("lateMs") == 30);
        check(late.getJSONObject(1).getInt("lateMs") == 500);
        check(late.getJSONObject(2).getInt("lateMs") == 999);
        check(!poll(tokens[1]).has("lateBuzzes"));
        state.remove("buzzer");
        state.put("open", true);
        int retry = room.handle(publish).getInt("round");
        check(!poll(host).has("lateBuzzes"));
        check(buzz(tokens[3], closed).has("error"));
        check(buzz(tokens[3], retry).getBoolean("ok"));
    }
}
