import React from 'react';
import { isSafeHttpUrl } from '@/lib/playerHelpers';

export interface SafeMarkdownProps {
  content: string;
  className?: string;
}

type InlineToken =
  | { kind: 'text'; value: string }
  | { kind: 'bold'; value: string }
  | { kind: 'code'; value: string }
  | { kind: 'link'; label: string; url: string };

const INLINE_PATTERN =
  /\[([^\]]+)\]\(((?:[^()\s]+|\([^()\s]*\))+)\)|`([^`]+)`|\*\*([^*]+)\*\*|(https?:\/\/[^\s<>]+[^\s<>.,;!?])/g;

export function parseInlineTokens(text: string): InlineToken[] {
  const tokens: InlineToken[] = [];
  let lastIndex = 0;

  for (const match of text.matchAll(INLINE_PATTERN)) {
    const idx = match.index ?? 0;
    if (idx > lastIndex) {
      tokens.push({ kind: 'text', value: text.slice(lastIndex, idx) });
    }

    if (match[1] !== undefined && match[2] !== undefined) {
      const label = match[1];
      const url = match[2];
      if (isSafeHttpUrl(url)) {
        tokens.push({ kind: 'link', label, url });
      } else {
        tokens.push({ kind: 'text', value: label });
      }
    } else if (match[3] !== undefined) {
      tokens.push({ kind: 'code', value: match[3] });
    } else if (match[4] !== undefined) {
      tokens.push({ kind: 'bold', value: match[4] });
    } else if (match[5] !== undefined) {
      const bareUrl = match[5];
      if (isSafeHttpUrl(bareUrl)) {
        tokens.push({ kind: 'link', label: bareUrl, url: bareUrl });
      } else {
        tokens.push({ kind: 'text', value: bareUrl });
      }
    }

    lastIndex = idx + match[0].length;
  }

  if (lastIndex < text.length) {
    tokens.push({ kind: 'text', value: text.slice(lastIndex) });
  }

  return tokens;
}

function renderInline(text: string, keyPrefix: string): React.ReactNode[] {
  return parseInlineTokens(text).map((token, idx) => {
    const key = `${keyPrefix}-${idx}`;
    switch (token.kind) {
      case 'bold':
        return <strong key={key}>{token.value}</strong>;
      case 'code':
        return (
          <code key={key} className="text-break">
            {token.value}
          </code>
        );
      case 'link':
        return (
          <a
            key={key}
            href={token.url}
            target="_blank"
            rel="noopener noreferrer"
            className="text-info text-break text-decoration-underline"
          >
            {token.label}
          </a>
        );
      default:
        return <React.Fragment key={key}>{token.value}</React.Fragment>;
    }
  });
}

export function SafeMarkdown({ content, className }: SafeMarkdownProps) {
  const lines = content.replace(/\r\n?/g, '\n').split('\n');
  const blocks: React.ReactNode[] = [];
  let listItems: string[] = [];
  let paragraphLines: string[] = [];

  const flushParagraph = (index: number) => {
    if (paragraphLines.length === 0) return;
    const linesCopy = [...paragraphLines];
    paragraphLines = [];
    blocks.push(
      <p key={`p-${index}`} className="mb-0 text-break">
        {linesCopy.map((line, lineIdx) => (
          <React.Fragment key={`pl-${lineIdx}`}>
            {renderInline(line, `p-${index}-${lineIdx}`)}
            {lineIdx < linesCopy.length - 1 && <br />}
          </React.Fragment>
        ))}
      </p>
    );
  };

  const flushList = (index: number) => {
    if (listItems.length === 0) return;
    const itemsCopy = [...listItems];
    listItems = [];
    blocks.push(
      <ul key={`ul-${index}`} className="mb-0 ps-3 d-flex flex-column gap-1">
        {itemsCopy.map((item, itemIdx) => (
          <li key={`li-${itemIdx}`} className="text-break">
            {renderInline(item, `ul-${index}-${itemIdx}`)}
          </li>
        ))}
      </ul>
    );
  };

  lines.forEach((rawLine, idx) => {
    const trimmed = rawLine.trim();

    if (!trimmed) {
      flushParagraph(idx);
      flushList(idx);
      return;
    }

    const headingMatch = /^(#{1,3})\s+(.+)$/.exec(trimmed);
    if (headingMatch) {
      flushParagraph(idx);
      flushList(idx);
      const level = headingMatch[1].length;
      const headingText = headingMatch[2];
      const headingClass =
        level === 1 ? 'h5 fw-bold mb-0 mt-1 text-break' : 'h6 fw-bold mb-0 mt-1 text-break';
      blocks.push(
        <div key={`h-${idx}`} role="heading" aria-level={level + 1} className={headingClass}>
          {renderInline(headingText, `h-${idx}`)}
        </div>
      );
      return;
    }

    const listMatch = /^[-*]\s+(.+)$/.exec(trimmed);
    if (listMatch) {
      flushParagraph(idx);
      listItems.push(listMatch[1]);
      return;
    }

    flushList(idx);
    paragraphLines.push(rawLine);
  });

  flushParagraph(lines.length);
  flushList(lines.length);

  return (
    <div className={`mf-markdown d-flex flex-column gap-2 ${className ?? ''}`.trim()}>
      {blocks}
    </div>
  );
}
