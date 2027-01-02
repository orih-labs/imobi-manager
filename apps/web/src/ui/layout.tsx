import { Stack as MuiStack, Typography as MuiTypography } from '@mui/material';
import type { StackProps, SxProps, Theme, TypographyProps } from '@mui/material';
import type { ReactNode } from 'react';

type StackExtra = {
  alignItems?: string | Record<string, string>;
  justifyContent?: string | Record<string, string>;
  flexWrap?: string | Record<string, string>;
};

type TypographyExtra = {
  fontWeight?: number | string | Record<string, number | string>;
  display?: string | Record<string, string>;
};

function mergeSx(base: SxProps<Theme>, extra?: SxProps<Theme>): SxProps<Theme> {
  if (!extra) return base;
  return (Array.isArray(extra) ? [base, ...extra] : [base, extra]) as SxProps<Theme>;
}

/** MUI 9 removeu atalhos de sistema do Stack; mantemos a API ergonômica via sx. */
export function Stack({
  alignItems, justifyContent, flexWrap, sx, ...rest
}: StackProps & StackExtra & { sx?: SxProps<Theme>; children?: ReactNode }) {
  return (
    <MuiStack
      {...rest}
      sx={mergeSx({ alignItems, justifyContent, flexWrap }, sx)}
    />
  );
}

/** Idem para Typography: fontWeight/display viram sx. */
export function Typography({
  fontWeight, display, sx, ...rest
}: TypographyProps & TypographyExtra & { sx?: SxProps<Theme>; children?: ReactNode }) {
  return (
    <MuiTypography
      {...rest}
      sx={mergeSx({ fontWeight, display }, sx)}
    />
  );
}
