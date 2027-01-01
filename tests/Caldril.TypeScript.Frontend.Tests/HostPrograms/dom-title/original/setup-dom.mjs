import { JSDOM } from "jsdom";

globalThis.document = new JSDOM("<title>Preview</title>").window.document;
