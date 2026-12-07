;;; 7장. 비용 — "계획마다 값이 다르면? 가장 싼 계획을 찾으려면?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/07-costs.lisp            (첫 계획)
;;;       scripts/lisp/run.sh docs/dsl-examples/07-costs.lisp docs/dsl-examples/07-costs.run.lisp  (모든 계획, 가장 싼 계획)
;;;
;;; operator의 add 리스트 다음 자리에 비용을 적는다. 숫자도 되고, precondition에서 묶인 변수도 된다.
;;; 비용을 생략하면 1이다. 계획의 비용은 operator 비용의 합이다.
;;; 3장의 세계에 거리(distance)를 더했다. shelf-a <-> packing 지름길은 짧아 보이지만 거리 5,
;;; aisle을 거치면 1 + 1 = 2다.
;;; 기본 탐색(:which :first)은 비용을 보지 않는다: go-to의 one-step method가 먼저라 지름길을 탄다.
;;; :optimize-cost t를 주면 더 싼 계획을 계속 찾아 가장 싼 것을 돌려준다.

(in-package :shop-user)

(defdomain warehouse-07
  (
   ;; (:operator 머리 precondition 지울-사실 더할-사실 비용)
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to) (distance ?from ?to ?d))
              ((at ?r ?from))
              ((at ?r ?to))
              ?d)

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   ;; 3장에서는 go-to가 갈래 셋인 :method 하나였다. 갈래는 if/else라서 처음 맞는 갈래만 쓰이고,
   ;; 다른 갈래는 대안이 되지 못한다. 대안으로 두려면 :method를 따로 정의한다.
   ;; 별도 :method들은 위에서부터 시도되고, 되감기(backtracking) 때 다음 것이 시도된다.
   (:method (go-to ?r ?to)
            already-there
            ((at ?r ?to))
            ())

   (:method (go-to ?r ?to)
            one-step
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to)))

   (:method (go-to ?r ?to)
            via-aisle
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   (:method (fetch ?b ?to)
            ((robot ?r) (at ?b ?from))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)))))

(defproblem ch07 warehouse-07
  ((robot r1) (at r1 dock) (hand-empty r1) (at box1 shelf-a)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle)
   (connected aisle packing) (connected packing aisle)
   (connected shelf-a packing) (connected packing shelf-a)
   (distance dock aisle 1) (distance aisle dock 1)
   (distance aisle shelf-a 1) (distance shelf-a aisle 1)
   (distance aisle shelf-b 1) (distance shelf-b aisle 1)
   (distance aisle packing 1) (distance packing aisle 1)
   (distance shelf-a packing 5) (distance packing shelf-a 5))
  ((fetch box1 packing)))
