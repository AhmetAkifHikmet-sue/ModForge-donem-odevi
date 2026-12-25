import { describe, expect, it } from 'vitest';
import { parseInlineTokens } from '../src/components/ui/SafeMarkdown';

describe('SafeMarkdown parseInlineTokens', () => {
  it('parses markdown links, bold segments, inline code, and bare URLs safely', () => {
    const tokens = parseInlineTokens(
      '**Kaynak (Nexus Mods):** [https://www.nexusmods.com/skyrimspecialedition/mods/266](https://www.nexusmods.com/skyrimspecialedition/mods/266) — `4.3.5`'
    );

    expect(tokens).toEqual([
      { kind: 'bold', value: 'Kaynak (Nexus Mods):' },
      { kind: 'text', value: ' ' },
      {
        kind: 'link',
        label: 'https://www.nexusmods.com/skyrimspecialedition/mods/266',
        url: 'https://www.nexusmods.com/skyrimspecialedition/mods/266',
      },
      { kind: 'text', value: ' — ' },
      { kind: 'code', value: '4.3.5' },
    ]);
  });

  it('strips unsafe javascript URLs back to plain text', () => {
    const tokens = parseInlineTokens('[Click me](javascript:alert(1)) and https://modforge.dev/docs');
    expect(tokens).toEqual([
      { kind: 'text', value: 'Click me' },
      { kind: 'text', value: ' and ' },
      { kind: 'link', label: 'https://modforge.dev/docs', url: 'https://modforge.dev/docs' },
    ]);
  });
});
