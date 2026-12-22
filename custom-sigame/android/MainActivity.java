package local.sigame.room;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.Typeface;
import android.os.Bundle;
import android.view.WindowManager;
import android.widget.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.Collections;

public final class MainActivity extends Activity {
    private RoomServer server;
    private TextView status, players, host, version;
    private Button start, load, reset;
    private LinearLayout box;
    private final SecureRandom random = new SecureRandom();

    private TextView label(String value, int size, int color) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextSize(size);
        text.setTextColor(color);
        text.setPadding(0, 20, 0, 18);
        box.addView(text);
        return text;
    }

    private Button button(String text) {
        Button b = new Button(this);
        b.setText(text);
        b.setAllCaps(false);
        b.setTextSize(17);
        box.addView(b);
        return b;
    }

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        ScrollView scroll = new ScrollView(this);
        scroll.setFitsSystemWindows(true);
        scroll.setBackgroundColor(Color.rgb(12, 26, 65));
        box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        int pad = Math.round(22 * getResources().getDisplayMetrics().density);
        box.setPadding(pad, 3*pad, pad, 3*pad);
        scroll.addView(box);
        setContentView(scroll);
        label("Своя комната", 31, Color.WHITE).setTypeface(Typeface.DEFAULT_BOLD);
        status = label("", 18, 0xff78edd2);
        players = label("", 21, Color.WHITE);
        host = label("", 18, 0xffffcf77);
        start = button("Открыть комнату");
        start.setOnClickListener(v -> {
            if (server == null) openRoom();
            else new AlertDialog.Builder(this).setMessage("Закрыть комнату и удалить ответы и счёт?")
                .setNegativeButton("Отмена", null).setPositiveButton("Закрыть", (d,w) -> stopRoom()).show();
        });
        version = label("", 15, 0xffbbcaf1);
        load = button("Выбрать HTML с правилами");
        load.setOnClickListener(v -> startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
            .addCategory(Intent.CATEGORY_OPENABLE).setType("text/html"), 10));
        reset = button("Вернуть встроенную игру");
        reset.setOnClickListener(v -> { deleteFile("custom.html"); update(); });
        label("Используйте доверенную Wi-Fi сеть. Соединение по HTTP без шифрования. Загружайте только проверенные HTML-файлы. Оставьте это окно открытым во время игры.", 15, 0xffbbcaf1);
        stopRoom();
    }

    private void update() {
        boolean custom = getFileStreamPath("custom.html").isFile();
        version.setText(custom ? "Выбрана своя игра" : "Встроенная игра");
        reset.setVisibility(custom && server == null ? 0 : 8);
        load.setVisibility(server == null ? 0 : 8);
        start.setText(server == null ? "Открыть комнату" : "Закрыть комнату");
    }

    private static String read(InputStream source) throws IOException {
        try (InputStream in = source; ByteArrayOutputStream out = new ByteArrayOutputStream()) {
            byte[] buffer = new byte[8192];
            int n;
            while ((n = in.read(buffer)) != -1) {
                if (out.size() + n > 2097152) throw new IOException("Максимальный размер 2 МБ");
                out.write(buffer, 0, n);
            }
            String html = out.toString("UTF-8");
            if (!html.toLowerCase(java.util.Locale.ROOT).contains("<html")) throw new IOException("Нужен HTML-файл");
            return html;
        }
    }

    @Override protected void onActivityResult(int code, int result, Intent data) {
        super.onActivityResult(code, result, data);
        if (code != 10 || result != RESULT_OK || data == null || server != null) return;
        try {
            String html = read(getContentResolver().openInputStream(data.getData()));
            try (FileOutputStream out = openFileOutput("new.html", MODE_PRIVATE)) {
                out.write(html.getBytes(StandardCharsets.UTF_8));
            }
            if (!getFileStreamPath("new.html").renameTo(getFileStreamPath("custom.html"))) throw new IOException();
            update();
        } catch (Exception e) { status.setText("Не удалось открыть файл. " + e.getMessage()); }
    }

    private void openRoom() {
        try {
            NetworkInterface wifi = NetworkInterface.getByName("wlan0");
            String ip = null;
            if (wifi != null) for (InetAddress a : Collections.list(wifi.getInetAddresses())) {
                if (a instanceof Inet4Address && a.isSiteLocalAddress()) ip = a.getHostAddress();
            }
            if (ip == null) throw new IOException("Подключитесь к домашнему Wi-Fi");
            String page = read(getFileStreamPath("custom.html").isFile() ? openFileInput("custom.html") : getAssets().open("game.html"));
            String hostPin = String.valueOf(10000000 + random.nextInt(90000000));
            server = new RoomServer(ip, page, new Room(hostPin));
            server.start(5000, false);
            getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            String url = "http://" + ip + ":8787/";
            status.setText("Комната открыта  •  Wi-Fi");
            players.setText("Игрокам\n" + url + "\nВход по имени");
            host.setText("Только ведущему\n" + url + "?host\nКод ведущего  " + hostPin);
            update();
        } catch (Exception e) {
            stopRoom();
            status.setText("Не удалось открыть комнату. " + e.getMessage());
        }
    }

    private void stopRoom() {
        if (server != null) server.stop();
        server = null;
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        status.setText("Подключите устройства к одной сети Wi-Fi");
        players.setText("");
        host.setText("");
        update();
    }

    @Override protected void onDestroy() {
        stopRoom();
        super.onDestroy();
    }
}
