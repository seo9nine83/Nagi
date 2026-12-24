"use strict";

const host = window.chrome.webview;
let ids = [];
let player;
let opened = false;
let ready = false;

function next() {
    const id = ids.shift();
    if (!id) return false;
    player.loadVideoById(id);
    return true;
}

window.onYouTubeIframeAPIReady = () => {
    player = new YT.Player("video", {
        width: "100%",
        height: "100%",
        videoId: ids.shift(),
        playerVars: { autoplay: 1, controls: 0, disablekb: 1, iv_load_policy: 3, rel: 0, playsinline: 1, origin: location.origin },
        events: {
            onReady: () => { ready = true; player.playVideo(); },
            onStateChange: event => {
                if (event.data === YT.PlayerState.PLAYING && !opened) {
                    opened = true;
                    host.postMessage("opened");
                } else if (event.data === YT.PlayerState.ENDED) {
                    host.postMessage("ended");
                }
            },
            // A video that can't be embedded: try the next result.
            onError: event => {
                if (opened || !next()) host.postMessage("failed YouTube error " + event.data);
            }
        }
    });
    setInterval(() => {
        if (ready && opened) host.postMessage("time " + player.getCurrentTime() + " " + (player.getDuration() || "-"));
    }, 250);
};

host.addEventListener("message", event => {
    const command = event.data;
    if (command.startsWith("open ")) {
        ids = command.slice(5).split(",");
        const api = document.createElement("script");
        api.src = "https://www.youtube.com/iframe_api";
        api.onerror = () => host.postMessage("failed YouTube can't be reached");
        document.head.appendChild(api);
    } else if (ready && command.startsWith("seek ")) player.seekTo(Number(command.slice(5)), true);
    else if (ready && command === "pause") player.pauseVideo();
    else if (ready && command === "play") player.playVideo();
});
