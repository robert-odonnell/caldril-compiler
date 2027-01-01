// The classes of ASCII characters, by code.
export class Ascii {
  static isAsciiUpper(code: number): boolean {
    return code >= 65 && code <= 90;
  }

  static isAsciiLower(code: number): boolean {
    return code >= 97 && code <= 122;
  }

  static isAsciiAlpha(code: number): boolean {
    return Ascii.isAsciiUpper(code) || Ascii.isAsciiLower(code);
  }

  static isAsciiDigit(code: number): boolean {
    return code >= 48 && code <= 57;
  }

  static isAsciiAlnum(code: number): boolean {
    return Ascii.isAsciiAlpha(code) || Ascii.isAsciiDigit(code);
  }

  static isAsciiWhitespace(code: number): boolean {
    return code === 32 || code === 9 || code === 10 || code === 13;
  }

  static isAsciiHexDigit(code: number): boolean {
    return Ascii.isAsciiDigit(code) || (code >= 65 && code <= 70) || (code >= 97 && code <= 102);
  }
}
