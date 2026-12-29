export function isRpcAddress(value: string): boolean {
  try {
    return ["http:", "https:", "ws:", "wss:"].includes(new URL(value.trim()).protocol);
  } catch {
    return false;
  }
}

export function splitRpcAddress(address: string) {
  try {
    const url = new URL(address);
    const path = url.pathname === "/" ? "" : url.pathname;
    return {
      scheme: url.protocol.startsWith("ws") ? "WS" : "HTTP",
      host: url.host,
      rest: `${path}${url.search}`,
    };
  } catch {
    return { scheme: "?", host: address, rest: "" };
  }
}
