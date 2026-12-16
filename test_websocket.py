import asyncio
import websockets

async def main():
    uri = "ws://localhost:5029/ws"

    async with websockets.connect(uri) as websocket:
        print("WebSocket Connected Successfully!")
        print("Waiting for rental notifications...")

        while True:
            message = await websocket.recv()
            print("Notification:", message)

asyncio.run(main())