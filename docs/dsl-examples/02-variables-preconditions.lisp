;;; 2장. 변수와 precondition — "같은 동작을 여러 곳에 쓰려면? 못 하는 상황은 어떻게 막나?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/02-variables-preconditions.lisp
;;;
;;; 1장의 operator를 ?변수로 일반화했다. ?로 시작하는 이름이 변수다.
;;; precondition이 state와 맞아야만 실행되고, 그때 변수에 값이 채워진다.
;;; 이 operator 이름과 사실 이름은 이후 장에서 그대로 쓴다.

(in-package :shop-user)

(defdomain warehouse-02
  (
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to))   ; 지금 ?from에 있고 길이 있어야
              ((at ?r ?from))
              ((at ?r ?to)))

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))))

;;; 길이 끊긴 창고: aisle -> shelf-a 연결이 없다. 이 문제만 풀면 계획이 없다 (plan.sh exit 1).
(defproblem ch02-blocked warehouse-02
  ((at r1 dock) (hand-empty r1) (at box1 shelf-a)
   (connected dock aisle))
  ((!move r1 dock aisle)
   (!move r1 aisle shelf-a)
   (!pick-up r1 box1 shelf-a)))

;;; 주 예시 (마지막 problem이 풀린다): 길이 다 있다.
(defproblem ch02-ok warehouse-02
  ((at r1 dock) (hand-empty r1) (at box1 shelf-a)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle packing) (connected packing aisle))
  ((!move r1 dock aisle)
   (!move r1 aisle shelf-a)
   (!pick-up r1 box1 shelf-a)
   (!move r1 shelf-a aisle)
   (!move r1 aisle packing)
   (!drop r1 box1 packing)))
