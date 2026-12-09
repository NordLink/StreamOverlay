import { ConfigService } from '../services/configService.js';
import { ConnectionService } from '../services/connectionService.js';
import { Chat } from '../components/chat.js';
import { ChannelHeader } from '../components/channelHeader.js';
import { ViewerStats } from '../components/viewerStats.js';
import { GameWorld } from '../components/gameworld/gameWorld.js';
import { SnowOverlay } from '../components/effects/snowOverlay.js';

(async () => {
    const configService = new ConfigService();
    const config = await configService.getConfigSafe({});

    // Снег поверх всего оверлея
    const snow = new SnowOverlay(document.body, {
        count: 120,
        minSpeed: 22,
        maxSpeed: 45,
        minSize: 1,
        maxSize: 3,
        wind: 8,
        opacity: 0.75
    });

    // const header = new ChannelHeader("channel-name", config.channelHeader);

    const streamHub = new ConnectionService("/chat-hub");

    const gameWorld = new GameWorld(
        "world",
        {},
        (duelData) => {
            if (streamHub && streamHub.sendDuelResult) {
                streamHub.sendDuelResult(
                    duelData.winnerKey,
                    duelData.winnerDisplayName,
                    duelData.winnerColor,
                    duelData.loserKey,
                    duelData.loserDisplayName,
                    duelData.loserColor,
                    duelData.timestamp
                );
            }
        },
        streamHub
    );
    gameWorld.init();

    streamHub.onChannelInfoCallback = (payload) => {
        const platform = (payload?.platform || "").toLowerCase();
        if (platform) {
            header.updateChannel(platform, payload?.displayName || payload?.login);
        }
    };

    streamHub.onChatMessageCallback = (payload) => {
        gameWorld.spawnFromMessage(payload);
    };

    // header.render();
    await streamHub.start();
})();