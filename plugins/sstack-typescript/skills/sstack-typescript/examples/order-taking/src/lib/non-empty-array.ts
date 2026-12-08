// 1つ以上の要素を持つ配列（ルール3: 空であってはならない配列は、型で空を表せないようにする）。
// 純粋なライブラリ。業務の概念は置かない。どの層から使ってもよい。

export type NonEmptyArray<T> = readonly [T, ...T[]];

/** 配列が1つ以上の要素を持つか。true なら NonEmptyArray として扱える */
export const isNonEmpty = <T>(items: readonly T[]): items is NonEmptyArray<T> => items.length > 0;
