
import asyncio
import getpass
import json
from urllib.parse import urlencode

import websockets


async def main():
    token = getpass.getpass("JWT token (input hidden): ").strip()

    if not token:
        print("Token is required.")
        return

    resource_id = input("Resource ID [4293-R1]: ").strip() or "4293-R1"

    query = urlencode({"access_token": token})
    uri = f"ws://localhost:5029/ws?{query}"

    try:
        async with websockets.connect(uri) as websocket:
            print("WebSocket connected successfully!")

            subscription = {
                "action": "subscribe",
                "resourceId": resource_id
            }

            await websocket.send(json.dumps(subscription))

            response = await websocket.recv()
            print("Server response:", response)

            print("Waiting for rental notifications...")

            while True:
                message = await websocket.recv()
                print("Notification:", message)

    except websockets.exceptions.WebSocketException as ex:
        print("WebSocket error:", ex)
    except KeyboardInterrupt:
        print("Client stopped.")


if __name__ == "__main__":
    asyncio.run(main())
