/** @jsxRuntime classic */ /** @jsx React.createElement */ /** @jsxFrag Whole */
import { React, Whole } from "./parts";
const a = { b: 1 }, list = [1]; declare namespace JSX { interface IntrinsicElements { [name: string]: any } interface Element { } }
export const elements = [<x-y {...a} />, <x-y>{...list}</x-y>, <x-y c="d" {...a}>text{1}{...list}</x-y>, <></>, <Whole a:b="1">{ }</Whole>];
